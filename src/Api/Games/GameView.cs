using Api.Rooms;

namespace Api.Games;

public enum Stage
{
    /// <summary>The actor has not seen the movie. The team can still pass the turn.</summary>
    Ready,

    /// <summary>Only the actor sees the movie.</summary>
    Shown,
    Acting,
    Paused,

    /// <summary>The actor said "They got it!", and the rivals can object.</summary>
    Claimed,
}

/// <param name="Letters">The title in English letters, for a phone that may see it and whose owner reads no Tamil.</param>
public record TurnView(
    Guid Id, Team Team, Guid? ActorId, Stage Stage, int? Seconds, int BonusSeconds, int UsedMs, int? ObjectMs, Guid? MovieId, string? Title, bool CanSwap,
    bool ManyMovies, int PassesLeft, int Guessed, Guid? LastGuessedId, string? Letters);

public record PlayedMovie(Guid Id, string Title, bool Guessed);

/// <param name="Movies">Only in a round with many movies. A guess there is never replayed, so the titles are no secret any more.</param>
/// <param name="Title">Empty while the host can still undo a correct guess, because a replay with a known title is no game.</param>
public record LastTurnView(Guid TurnId, Team Team, string? Actor, Result? Result, Decider? DecidedBy, int Points, string? Title, bool CanUndo, bool ManyMovies, IReadOnlyList<PlayedMovie> Movies);

public record GameView(
    Guid Id, bool Ended, IReadOnlyList<int> Rounds, int Round, int TurnsPerTeam, int TurnInRound, bool TimersOff, int Red, int Blue, TurnView? Turn, LastTurnView? Last, Guid? NextActorId)
{
    /// <summary>The one place that decides who may see the movie.</summary>
    public static GameView For(Play play, Sender sender, string? lastActor, string? letters, DateTimeOffset now)
    {
        var game = play.Game;
        var turn = play.Turn;
        return new(
            game.Id,
            game.EndedAt is not null,
            game.Rounds,
            game.Round,
            game.TurnsPerTeam,
            play.Turns.Count(t => t.Round == game.Round),
            game.TimersOff,
            play.Score(Team.Red),
            play.Score(Team.Blue),
            turn is null ? null : ViewOf(play, turn, sender, letters, now),
            play.LastTurn is { } last ? ViewOf(play, last, lastActor) : null,
            play.NextActor?.Id);
    }

    private static TurnView ViewOf(Play play, Turn turn, Sender sender, string? letters, DateTimeOffset now)
    {
        var movie = play.Movie;
        var stage = turn switch
        {
            { ClaimedAt: not null } => Stage.Claimed,
            { RunningSince: not null } => Stage.Acting,
            { StartedAt: not null } => Stage.Paused,
            _ => movie is null ? Stage.Ready : Stage.Shown,
        };

        // The TV has no player, so it never gets the movie. Neither does a host whose own team is guessing.
        var isActor = sender.Player is { } me && me.Id == turn.ActorId;
        var isReferee = sender.Player is { } other && other.Team != turn.Team && turn.StartedAt is not null;
        var round = Games.Round.Get(turn.Round);
        return new(
            turn.Id,
            turn.Team,
            turn.ActorId,
            stage,
            turn.StartedAt is not null ? turn.Seconds : play.Game.TimersOff ? null : round.Seconds,
            round.BonusSeconds,
            turn.UsedAt(now),
            turn.ClaimedAt is { } claimed ? (int)Math.Max(0, (claimed + play.TimeToObject - now).TotalMilliseconds) : null,
            movie?.Id,
            isActor || isReferee ? movie?.Title : null,
            isActor && stage == Stage.Shown && !turn.Swapped,
            round.ManyMovies,
            play.PassesLeft,
            play.Movies.Count(m => m.TurnId == turn.Id && m.Result == Result.Guessed),
            play.Movies.LastOrDefault(m => m.TurnId == turn.Id && m.Result == Result.Guessed)?.Id,
            isActor || isReferee ? letters : null);
    }

    private static LastTurnView ViewOf(Play play, Turn last, string? actor)
    {
        var movie = play.Movies.LastOrDefault(m => m.TurnId == last.Id && m.DecidedBy is not null);
        var many = Games.Round.Get(last.Round).ManyMovies;
        var played = many ? play.Movies.Where(m => m.TurnId == last.Id && m.DecidedBy is not null).Select(m => new PlayedMovie(m.Id, m.Title, m.Result == Result.Guessed)).ToList() : [];
        var canUndo = many ? played.Exists(m => m.Guessed) : !play.HasBegun(play.Turn);
        return new(
            last.Id, last.Team, actor, movie?.Result, movie?.DecidedBy, many ? played.Count(m => m.Guessed) : movie?.Points ?? 0,
            !many && movie?.Result == Result.Guessed && canUndo ? null : movie?.Title,
            canUndo,
            many,
            played);
    }
}
