using System.Security.Cryptography;
using System.Text;
using Api.Movies;
using Api.Rooms;

namespace Api.Games;

public enum Move
{
    /// <summary>The actor sees the movie.</summary>
    Show,
    Swap,
    Start,
    GotIt,
    TheyGotIt,
    NotYet,
    Skip,

    /// <summary>Another player acts instead.</summary>
    GiveTo,
    Pause,
    Resume,
    Undo,
}

/// <summary>Who sent a move. The TV and strangers have no player and are not the host.</summary>
public record Sender(Player? Player, bool IsHost);

/// <summary>
/// The rules of a running game. It holds everything in memory and knows nothing about the database or HTTP, so the
/// rules can be tested in milliseconds. The caller locks the room, so moves arrive one at a time.
/// </summary>
/// <param name="game">The running game, or the last one.</param>
/// <param name="turns">All turns of the game, in order.</param>
/// <param name="movies">All movies dealt in the game, in order.</param>
/// <param name="players">Everyone in the room now.</param>
/// <param name="timeToObject">How long the rivals have to object to "They got it!".</param>
public class Play(Game game, List<Turn> turns, List<TurnMovie> movies, IReadOnlyList<Player> players, TimeSpan timeToObject)
{
    public TimeSpan TimeToObject => timeToObject;

    public Game Game => game;
    public IReadOnlyList<Turn> Turns => turns;
    public IReadOnlyList<TurnMovie> Movies => movies;

    /// <summary>The turn being played. A game that ended has none.</summary>
    public Turn? Turn => game.EndedAt is null ? turns.LastOrDefault(t => t.FinishedAt is null) : null;

    /// <summary>The movie being acted, or shown to the actor.</summary>
    public TurnMovie? Movie => Turn is { } turn ? movies.LastOrDefault(m => m.TurnId == turn.Id && m.Result is null) : null;

    /// <summary>
    /// True when the actor is waiting for the next movie of the same turn. The caller deals one before it saves,
    /// because the list is in the database.
    /// </summary>
    public bool WantsNextMovie => Turn is { StartedAt: not null } && Movie is null;

    /// <summary>Who will act for the other team after this turn, so that they can get ready. Null when nobody will.</summary>
    public Player? NextActor => Turn is { } turn && (!RoundIsOver() || MoreRounds()) ? Suggest(Other(turn.Team), turn.Number + 1) : null;

    public Turn? LastTurn => turns.LastOrDefault(t => t.FinishedAt is not null);

    public int Score(Team team) => turns.Where(t => t.Team == team).Sum(t => movies.Where(m => m.TurnId == t.Id).Sum(m => m.Points));

    public static Play Start(Room room, IReadOnlyList<int> rounds, bool timersOff, Team firstTeam, IReadOnlyList<Player> players, TimeSpan timeToObject, DateTimeOffset now)
    {
        var game = new Game
        {
            Id = Guid.CreateVersion7(now),
            RoomId = room.Id,
            HostId = room.HostId,
            StartedAt = now,
            FirstTeam = firstTeam,
            Rounds = [.. rounds.Order()],
            Round = rounds.Min(),
            TimersOff = timersOff,
        };
        var play = new Play(game, [], [], players, timeToObject);
        game.TurnsPerTeam = play.LargerTeam();
        play.NextTurn(now);
        return play;
    }

    /// <summary>
    /// When the clock changes something by itself. Nothing runs in the background: the first request after this
    /// moment calls Settle, so a restart loses nothing.
    /// </summary>
    public DateTimeOffset? DueAt() => Turn switch
    {
        { ClaimedAt: { } claimed } => claimed + TimeToObject,
        { RunningSince: { } since, Seconds: { } seconds } turn => since.AddMilliseconds((seconds * 1000) - turn.UsedMs),
        _ => null,
    };

    /// <summary>Records what the clock decided. Call it before every move, so a tap that comes too late changes nothing.</summary>
    public void Settle(DateTimeOffset now)
    {
        if (DueAt() is not { } due || due > now)
        {
            return;
        }

        if (Turn!.ClaimedAt is not null)
        {
            Decide(Result.Guessed, Decider.Actor, due);
            if (Turn is { StartedAt: not null } same)
            {
                same.RunningSince = now; // The next movie appears now, so the clock goes on from now.
            }
        }
        else
        {
            Finish(Result.TimeUp, Decider.Clock, due);
        }
    }

    /// <summary>
    /// Returns false when this sender may not do this. A move that no longer fits, such as a second "Got it" for the
    /// same movie, is not an error: it changes nothing, and the phone gets the current state.
    /// </summary>
    public bool TryMove(Move move, Sender sender, Guid turnId, Guid? movieId, Player? to, DateTimeOffset now)
    {
        if (move == Move.Undo)
        {
            return sender.IsHost && Undo(turnId, movieId, now);
        }

        if (Turn is not { } turn || turn.Id != turnId)
        {
            return true;
        }

        var isActor = sender.Player is { } me && me.Id == turn.ActorId;
        var isRival = sender.Player is { } other && other.Team != turn.Team;
        var isTeammate = sender.Player?.Team == turn.Team;
        var allowed = move switch
        {
            Move.Show or Move.Swap or Move.Start or Move.TheyGotIt => isActor,
            Move.GotIt or Move.NotYet => isRival || sender.IsHost,
            Move.Skip => isActor || sender.IsHost,
            Move.GiveTo => isTeammate || sender.IsHost,
            _ => sender.IsHost,
        };
        if (!allowed || (move == Move.GiveTo && to?.Team != turn.Team))
        {
            return false;
        }

        switch (move)
        {
            case Move.Start when Movie is not null && turn.StartedAt is null:
                turn.Seconds = game.TimersOff ? null : Round.Get(turn.Round).Seconds;
                turn.StartedAt = turn.RunningSince = now;
                break;

            // The tap names its movie, so a late one can never score the next movie by mistake.
            case Move.GotIt when Movie?.Id == movieId && turn.StartedAt is not null:
                Decide(Result.Guessed, isRival ? Decider.Rivals : Decider.Host, now);
                break;

            case Move.TheyGotIt when turn.RunningSince is not null && Movie?.Id == movieId:
                Stop(turn, now);
                turn.ClaimedAt = now;
                break;

            case Move.NotYet when turn.ClaimedAt is not null && Movie?.Id == movieId:
                turn.ClaimedAt = null;
                turn.RunningSince = now;
                break;

            // In a round with many movies, the actor passes on this one and gets another. A host who acts can still end
            // the whole turn, by naming no movie.
            case Move.Skip when Round.Get(turn.Round).ManyMovies && isActor && (movieId is not null || !sender.IsHost):
                if (PassesLeft > 0 && Movie?.Id == movieId && turn is { StartedAt: not null, ClaimedAt: null })
                {
                    Decide(Result.Skipped, Decider.Actor, now);
                }

                break;

            // Before the movie is shown, only the host can drop a turn. The actor can pass it to someone.
            case Move.Skip when Movie is not null || sender.IsHost:
                Finish(Result.Skipped, isActor ? Decider.Actor : Decider.Host, now);
                break;

            case Move.GiveTo when to!.Id != turn.ActorId:
                to.OnBreak = false;
                Release(turn, to, now);
                break;

            case Move.Pause when turn.RunningSince is not null:
                Stop(turn, now);
                break;

            case Move.Resume when turn is { StartedAt: not null, RunningSince: null, ClaimedAt: null }:
                turn.RunningSince = now;
                break;
        }

        return true;
    }

    /// <summary>Whether this move needs a movie from the list. The caller picks one, because the list is in the database.</summary>
    public bool WantsMovie(Move move, Sender sender, Guid turnId) =>
        Turn is { StartedAt: null } turn && turn.Id == turnId && sender.Player?.Id is { } me && me == turn.ActorId &&
        (move == Move.Show ? Movie is null : move == Move.Swap && Movie is not null && !turn.Swapped);

    public void Deal(Movie movie, DateTimeOffset now)
    {
        var turn = Turn!;
        if (Movie is { } swapped)
        {
            swapped.Result = Result.Swapped;
            turn.Swapped = true;
        }

        movies.Add(new TurnMovie
        {
            Id = Guid.CreateVersion7(now),
            RoomId = game.RoomId,
            TurnId = turn.Id,
            MovieId = movie.Id,
            Title = movie.Title,
            DealtAt = now,
            FromMs = turn.UsedAt(now),
        });
    }

    /// <summary>Call this after someone left, took a break or came in, so the suggested actor is someone who is there.</summary>
    public void PeopleChanged(DateTimeOffset now)
    {
        if (Turn is { } turn && !players.Any(p => p.Id == turn.ActorId && CanAct(p, turn.Team)))
        {
            Release(turn, Suggest(turn.Team, turn.Number), now);
        }
    }

    /// <summary>How many movies the actor may still give up on in this turn.</summary>
    public int PassesLeft => Turn is { } turn ? Math.Max(0, Round.Get(turn.Round).Passes - Of(turn).Count(m => m is { Result: Result.Skipped, DecidedBy: Decider.Actor })) : 0;

    /// <summary>For the rare evening that uses up the whole list.</summary>
    public void OutOfMovies(DateTimeOffset now) => FinishTurn(now);

    public void ChangeSettings(bool timersOff, int turnsPerTeam, DateTimeOffset now)
    {
        // Never during a turn: the clock that is running stays as it is, and the next Start reads the new setting.
        game.TimersOff = timersOff;

        // Both teams keep the same number, so it cannot go below what one of them already played.
        var played = turns.Count(t => t.Round == game.Round && (HasBegun(t) || t.FinishedAt is not null));
        game.TurnsPerTeam = Math.Clamp(turnsPerTeam, Math.Max(1, (played + 1) / 2), Room.MaxPlayers);
        if (Turn is { } turn && !HasBegun(turn) && turns.Count(t => t.Round == game.Round) > game.TurnsPerTeam * 2)
        {
            Drop(turn);
            NextTurn(now);
        }
    }

    public void End(DateTimeOffset now)
    {
        if (Movie is { } movie)
        {
            movie.Result = Result.Cancelled;
        }

        game.EndedAt = now;
    }

    /// <summary>A newcomer starts level with whoever acted least, so they get a chance soon but not several in a row.</summary>
    public static int StartingActs(IEnumerable<Player> team) => team.Select(p => (int?)p.Acts).Min() ?? 0;

    private void Finish(Result result, Decider by, DateTimeOffset now)
    {
        Record(result, by, now);
        FinishTurn(now);
    }

    /// <summary>Records a result for the movie. In a round with many movies, the turn goes on.</summary>
    private void Decide(Result result, Decider by, DateTimeOffset now)
    {
        var turn = Turn!;
        Record(result, by, now);
        if (turn.ClaimedAt is not null)
        {
            turn.ClaimedAt = null;
            turn.RunningSince = now; // The claim had stopped the clock.
        }

        var goesOn = Round.Get(turn.Round).ManyMovies && (turn.Seconds is not null || Of(turn).Count(m => m.DecidedBy is not null) < Round.MoviesWithoutTimer);
        if (!goesOn)
        {
            FinishTurn(now);
        }
    }

    private void Record(Result result, Decider by, DateTimeOffset now)
    {
        var turn = Turn!;
        if (Movie is { } movie)
        {
            var used = turn.UsedAt(now);
            movie.Result = result;
            movie.DecidedBy = by;
            movie.TookMs = used - movie.FromMs;
            movie.Points = result != Result.Guessed ? 0 : turn.Seconds is not null && used < Round.Get(turn.Round).BonusSeconds * 1000 ? 2 : 1;
        }
    }

    private void FinishTurn(DateTimeOffset now)
    {
        var turn = Turn!;
        Stop(turn, now);
        turn.ClaimedAt = null;
        turn.FinishedAt = now;
        if (players.FirstOrDefault(p => p.Id == turn.ActorId) is { } actor && turn.StartedAt is not null)
        {
            actor.Acts++;
        }

        game.Counted = true;
        NextTurn(now);
    }

    private void NextTurn(DateTimeOffset now)
    {
        if (RoundIsOver())
        {
            if (!MoreRounds())
            {
                game.EndedAt = now;
                return;
            }

            game.Round = game.Rounds.Where(r => r > game.Round).Min();
            game.TurnsPerTeam = LargerTeam();
        }

        var team = turns.Count % 2 == 0 ? game.FirstTeam : Other(game.FirstTeam);
        var number = (turns.LastOrDefault()?.Number ?? 0) + 1;
        turns.Add(new Turn
        {
            Id = Guid.CreateVersion7(now),
            GameId = game.Id,
            Number = number,
            Round = game.Round,
            Team = team,
            ActorId = Suggest(team, number)?.Id,
        });
    }

    /// <summary>
    /// Takes back the last result, as long as the next actor has not started. The turn comes back paused, with the
    /// time it had left, so the host can resume it or mark it correct.
    /// </summary>
    private bool Undo(Guid turnId, Guid? movieId, DateTimeOffset now)
    {
        // With many movies in one turn, there is nothing to replay: the clock has moved on. Take back only the point.
        if (turns.SingleOrDefault(t => t.Id == turnId) is { } rapid && Round.Get(rapid.Round).ManyMovies)
        {
            if (Of(rapid).SingleOrDefault(m => m.Id == movieId && m.Result == Result.Guessed) is { } taken)
            {
                taken.Result = Result.Skipped;
                taken.DecidedBy = Decider.Host;
                taken.Points = 0;
            }

            return true;
        }

        // The host names the turn to undo. A second tap finds it running again and does nothing.
        if (LastTurn is not { } last || last.Id != turnId || HasBegun(Turn))
        {
            return true;
        }

        if (turns.LastOrDefault(t => t.FinishedAt is null) is { } next)
        {
            Drop(next);
        }

        if (last.Round != game.Round)
        {
            game.Round = last.Round;
            game.TurnsPerTeam = turns.Count(t => t.Round == last.Round) / 2;
        }

        last.FinishedAt = null;
        game.EndedAt = null;
        if (last.StartedAt is not null && players.FirstOrDefault(p => p.Id == last.ActorId) is { } actor)
        {
            actor.Acts--;
        }

        if (movies.LastOrDefault(m => m.TurnId == last.Id && m.DecidedBy is not null) is { } movie)
        {
            movie.Result = null;
            movie.DecidedBy = null;
            movie.TookMs = null;
            movie.Points = 0;
        }

        // Its actor may have left in the meantime.
        PeopleChanged(now);
        return true;
    }

    /// <summary>Removes a turn that nobody has started. A movie its actor already saw stays with the turn before, so it cannot come back.</summary>
    private void Drop(Turn turn)
    {
        foreach (var movie in movies.Where(m => m.TurnId == turn.Id))
        {
            movie.Result ??= Result.Cancelled;
            movie.TurnId = LastTurn!.Id;
        }

        turns.Remove(turn);
    }

    /// <summary>Ends what the actor saw, and lets someone else act. The next movie is a new one, because the first actor knows this one.</summary>
    private void Release(Turn turn, Player? to, DateTimeOffset now)
    {
        if (Movie is { } seen)
        {
            seen.Result = Result.Cancelled;
        }

        turn.ActorId = to?.Id;
        turn.UsedMs = Round.Get(turn.Round).ManyMovies ? turn.UsedAt(now) : 0; // What the first actor used is gone.
        turn.StartedAt = turn.RunningSince = turn.ClaimedAt = null;
        turn.Seconds = null;
        turn.Swapped = false;
    }

    /// <summary>A turn that was handed over in the middle waits for its new actor, but it already has results.</summary>
    public bool HasBegun(Turn? turn) => turn is not null && (turn.StartedAt is not null || Of(turn).Any(m => m.DecidedBy is not null));

    private IEnumerable<TurnMovie> Of(Turn turn) => movies.Where(m => m.TurnId == turn.Id);

    private bool RoundIsOver() => turns.Count(t => t.Round == game.Round) >= game.TurnsPerTeam * 2;

    private bool MoreRounds() => game.Rounds.Any(r => r > game.Round);

    /// <summary>Somebody who acted least. The draw between them is always the same for one turn, because the screens announce it before.</summary>
    private Player? Suggest(Team team, int number)
    {
        var ready = players.Where(p => CanAct(p, team)).ToList();
        return ready.Where(p => p.Acts == ready.Min(r => r.Acts))
            .MinBy(p => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{game.Id} {number} {p.Id}"))), StringComparer.Ordinal);
    }

    private static bool CanAct(Player player, Team team) => player.Team == team && player is { OnBreak: false, LeftAt: null };

    private int LargerTeam() => Math.Max(1, Enum.GetValues<Team>().Max(t => players.Count(p => CanAct(p, t))));

    private static Team Other(Team team) => team == Team.Red ? Team.Blue : Team.Red;

    private static void Stop(Turn turn, DateTimeOffset now)
    {
        turn.UsedMs = turn.UsedAt(now);
        turn.RunningSince = null;
    }
}
