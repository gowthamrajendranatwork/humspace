using Api.Games;
using Api.Movies;
using Api.Rooms;

namespace Api.UnitTests;

/// <summary>The rules of the game, without a database. Time is a number that each test moves by hand.</summary>
public class PlayTests
{
    private static readonly Sender Host = new(null, true);
    private static readonly Sender Tv = new(null, false);

    private readonly List<Player> players = [.. new[] { Team.Red, Team.Red, Team.Blue, Team.Blue }.Select((t, i) => Person($"P{i}", t))];
    private DateTimeOffset now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
    private Play play = null!;

    private static Player Person(string name, Team team) => new() { Id = Guid.NewGuid(), Name = name, Team = team };

    private Sender Actor => new(players.Single(p => p.Id == play.Turn!.ActorId), false);
    private Sender Rival => new(players.First(p => p.Team != play.Turn!.Team), false);
    private Sender Teammate => new(players.First(p => p.Team == play.Turn!.Team && p.Id != play.Turn.ActorId), false);

    private void StartGame(params int[] rounds) => play = Play.Start(new Room { Id = Guid.NewGuid() }, rounds, false, Team.Red, players, TimeSpan.FromSeconds(5), now);

    private void Wait(double seconds)
    {
        now = now.AddSeconds(seconds);
        play.Settle(now);
    }

    private bool Do(Move move, Sender sender, Player? to = null, Guid? movie = null)
    {
        var turn = play.Turn ?? play.LastTurn!;
        if (play.WantsMovie(move, sender, turn.Id))
        {
            play.Deal(new Movie { Id = Guid.NewGuid(), Title = "Film" }, now);
            return true;
        }

        return play.TryMove(move, sender, turn.Id, movie ?? play.Movie?.Id, to, now);
    }

    private void Act()
    {
        Do(Move.Show, Actor);
        Do(Move.Start, Actor);
    }

    private GameView See(Sender sender) => GameView.For(play, sender, null, "Letters", now);

    [Fact]
    public void Teams_take_turns_until_each_player_had_one_then_the_game_ends()
    {
        StartGame(1);
        var teams = new List<Team>();
        while (play.Turn is { } turn)
        {
            teams.Add(turn.Team);
            Act();
            Do(Move.GotIt, Rival);
        }

        Assert.Equal([Team.Red, Team.Blue, Team.Red, Team.Blue], teams);
        Assert.Equal(4, play.Turns.Select(t => t.ActorId).Distinct().Count());
        Assert.Equal((2, 2), (play.Score(Team.Red), play.Score(Team.Blue)));
        Assert.NotNull(play.Game.EndedAt);
    }

    [Fact]
    public void The_next_actor_is_announced_a_turn_before()
    {
        StartGame(1, 2);
        while (play.Turn is { } turn)
        {
            var announced = See(Tv).NextActorId;
            Assert.Equal(announced, See(Tv).NextActorId);
            Act();
            Do(Move.GotIt, Rival);
            Assert.Equal(announced, play.Turn?.ActorId); // Also from one round to the next, and nobody after the last turn.
            Assert.NotEqual(turn.ActorId, announced);
        }
    }

    [Theory]
    [InlineData(59, 2)]
    [InlineData(61, 1)]
    public void A_guess_in_the_first_minute_earns_a_bonus(double seconds, int points)
    {
        StartGame(2);
        Act();
        Wait(seconds);
        Do(Move.GotIt, Rival);
        Assert.Equal(points, play.Score(Team.Red));
    }

    [Fact]
    public void Time_runs_out_without_anyone_asking_and_a_late_tap_changes_nothing()
    {
        StartGame(2);
        Act();
        var (turn, movie) = (play.Turn!, play.Movie!);
        Wait(121);
        Assert.Equal((Result.TimeUp, Decider.Clock, 120_000), (movie.Result!.Value, movie.DecidedBy!.Value, movie.TookMs!.Value));
        Assert.True(play.TryMove(Move.GotIt, new(players[2], false), turn.Id, movie.Id, null, now));
        Assert.Equal(0, play.Score(Team.Red));
        Assert.Equal(Team.Blue, play.Turn!.Team);
    }

    [Fact]
    public void The_warm_up_has_no_clock()
    {
        StartGame(1);
        Act();
        Wait(3600);
        Assert.Equal(Stage.Acting, See(Tv).Turn!.Stage);
        Assert.Null(See(Tv).Turn!.Seconds);
    }

    [Fact]
    public void Several_taps_score_once_and_a_tap_for_another_movie_scores_nothing()
    {
        StartGame(1);
        Act();
        Assert.True(Do(Move.GotIt, Rival, movie: Guid.NewGuid()));
        Assert.Equal(0, play.Score(Team.Red));
        var (turn, movie) = (play.Turn!, play.Movie!);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(play.TryMove(Move.GotIt, new(players[2], false), turn.Id, movie.Id, null, now));
        }

        Assert.Equal(1, play.Score(Team.Red));
        Assert.Equal(2, play.Turns.Count);
    }

    [Fact]
    public void Only_the_actor_sees_the_movie_first_then_the_rivals_and_never_the_others()
    {
        StartGame(1);
        Do(Move.Show, Actor);
        Assert.Equal("Film", See(Actor).Turn!.Title);
        Assert.All([Rival, Teammate, Tv, Host], s => Assert.Equal((null, null), (See(s).Turn!.Title, See(s).Turn!.Letters)));

        Do(Move.Start, Actor);
        Assert.All([Actor, Rival, Rival with { IsHost = true }], s => Assert.Equal(("Film", "Letters"), (See(s).Turn!.Title, See(s).Turn!.Letters)));
        Assert.All([Teammate, Tv, Host, Teammate with { IsHost = true }], s => Assert.Equal((null, null), (See(s).Turn!.Title, See(s).Turn!.Letters)));
    }

    [Fact]
    public void A_guessed_title_stays_hidden_while_the_host_can_still_undo()
    {
        StartGame(1);
        Act();
        Do(Move.GotIt, Rival);
        Assert.Equal((null, true), (See(Tv).Last!.Title, See(Tv).Last!.CanUndo));
        Act();
        Assert.Equal(("Film", false), (See(Tv).Last!.Title, See(Tv).Last!.CanUndo));
    }

    [Fact]
    public void Everyone_can_do_only_their_own_moves()
    {
        StartGame(1);
        Assert.False(Do(Move.Show, Rival));
        Act();
        Assert.False(Do(Move.GotIt, Teammate));
        Assert.False(Do(Move.GotIt, Actor));
        Assert.False(Do(Move.GotIt, Tv));
        Assert.False(Do(Move.TheyGotIt, Rival));
        Assert.False(Do(Move.Skip, Teammate));
        Assert.False(Do(Move.Pause, Actor));
        Assert.False(Do(Move.Undo, Actor));
        Assert.False(Do(Move.GiveTo, Teammate, players[2])); // Not to the other team.
        Assert.NotNull(play.Movie);
    }

    [Fact]
    public void They_got_it_stops_the_clock_and_counts_when_nobody_objects()
    {
        StartGame(2);
        Act();
        Wait(55);
        Do(Move.TheyGotIt, Actor);
        Wait(4);
        Assert.Equal((Stage.Claimed, 1000), (See(Tv).Turn!.Stage, See(Tv).Turn!.ObjectMs));
        Wait(1);
        Assert.Equal((Result.Guessed, Decider.Actor, 2), (play.Movies[0].Result, play.Movies[0].DecidedBy, play.Movies[0].Points));
    }

    [Fact]
    public void Not_yet_lets_the_clock_carry_on_from_where_it_stopped()
    {
        StartGame(2);
        Act();
        Wait(100);
        Do(Move.TheyGotIt, Actor);
        Wait(4);
        Do(Move.NotYet, Rival);
        Wait(19);
        Assert.Equal(119_000, See(Tv).Turn!.UsedMs);
        Wait(1);
        Assert.Equal(Result.TimeUp, play.Movies[0].Result);
    }

    [Fact]
    public void A_pause_keeps_the_time_that_was_left()
    {
        StartGame(2);
        Act();
        Wait(30);
        Do(Move.Pause, Host);
        Wait(600);
        Assert.Equal((Stage.Paused, 30_000), (See(Tv).Turn!.Stage, See(Tv).Turn!.UsedMs));
        Do(Move.Resume, Host);
        Wait(10);
        Assert.Equal(40_000, See(Tv).Turn!.UsedMs);
    }

    [Fact]
    public void The_host_can_mark_and_the_screen_says_so()
    {
        StartGame(1);
        Act();
        Do(Move.GotIt, Teammate with { IsHost = true });
        Assert.Equal((Decider.Host, 1), (See(Tv).Last!.DecidedBy, See(Tv).Last!.Points));
    }

    [Fact]
    public void Undo_brings_the_turn_back_paused_and_a_second_tap_does_nothing()
    {
        StartGame(2);
        var first = play.Turn!;
        Act();
        Wait(50);
        Do(Move.GotIt, Rival);
        Do(Move.Show, Actor); // The next actor already saw a movie.
        var acts = players.Sum(p => p.Acts);

        Assert.True(play.TryMove(Move.Undo, Host, first.Id, null, null, now));
        Assert.True(play.TryMove(Move.Undo, Host, first.Id, null, null, now));
        Assert.Same(first, play.Turn);
        Assert.Equal((Stage.Paused, 50_000), (See(Tv).Turn!.Stage, See(Tv).Turn!.UsedMs));
        Assert.Equal((0, acts - 1), (play.Score(Team.Red), players.Sum(p => p.Acts)));
        Assert.All(play.Movies, m => Assert.Equal(first.Id, m.TurnId)); // The seen movie is kept, so it cannot come back.

        Do(Move.GotIt, Host);
        Assert.Equal(2, play.Score(Team.Red));
        Assert.Equal(2, play.Turns.Count);
    }

    [Fact]
    public void Undo_also_goes_back_over_the_end_of_a_round_or_a_game()
    {
        StartGame(1, 2);
        play.ChangeSettings(false, 1, now);
        for (var i = 0; i < 2; i++)
        {
            Act();
            Do(Move.GotIt, Rival);
        }

        Assert.Equal((2, 2), (play.Game.Round, play.Game.TurnsPerTeam));
        play.TryMove(Move.Undo, Host, play.LastTurn!.Id, null, null, now);
        Assert.Equal((1, 1), (play.Game.Round, play.Game.TurnsPerTeam));

        Do(Move.Skip, Host);
        play.ChangeSettings(false, 1, now);
        for (var i = 0; i < 2; i++)
        {
            Act();
            Do(Move.GotIt, Rival);
        }

        Assert.NotNull(play.Game.EndedAt);
        play.TryMove(Move.Undo, Host, play.LastTurn!.Id, null, null, now);
        Assert.Null(play.Game.EndedAt);
        Assert.Equal(Stage.Paused, See(Tv).Turn!.Stage);
    }

    [Fact]
    public void A_teammate_can_take_the_turn_and_gets_a_new_movie()
    {
        StartGame(1);
        Do(Move.Show, Actor);
        var teammate = Teammate.Player!;
        Do(Move.GiveTo, Teammate, teammate);
        Assert.Equal(teammate.Id, play.Turn!.ActorId);
        Assert.Equal((Stage.Ready, Result.Cancelled), (See(Tv).Turn!.Stage, play.Movies[0].Result));
        Assert.Single(play.Turns);
    }

    [Fact]
    public void An_actor_who_takes_a_break_or_leaves_is_replaced()
    {
        StartGame(2);
        Act();
        Wait(100);
        var (first, second) = (Actor.Player!, Teammate.Player!);
        first.OnBreak = true;
        play.PeopleChanged(now);
        Assert.Equal((second.Id, Stage.Ready, 0), (play.Turn!.ActorId, See(Tv).Turn!.Stage, See(Tv).Turn!.UsedMs));

        second.LeftAt = now;
        play.PeopleChanged(now);
        Assert.Null(play.Turn.ActorId);
        Do(Move.Skip, Host);
        Assert.Equal(Team.Blue, play.Turn!.Team);
    }

    [Fact]
    public void Whoever_acted_least_is_next_and_a_newcomer_starts_level()
    {
        players[0].Acts = 3;
        players[1].Acts = 2;
        StartGame(1);
        Assert.Equal(players[1].Id, play.Turn!.ActorId);
        Assert.Equal(2, Play.StartingActs(players.Where(p => p.Team == Team.Red)));
        Assert.Equal(0, Play.StartingActs([]));
    }

    [Fact]
    public void A_movie_can_be_swapped_once()
    {
        StartGame(1);
        Do(Move.Show, Actor);
        Assert.True(See(Actor).Turn!.CanSwap);
        Do(Move.Swap, Actor);
        Do(Move.Swap, Actor);
        Assert.Equal(2, play.Movies.Count);
        Assert.False(See(Actor).Turn!.CanSwap);
    }

    [Fact]
    public void Turning_timers_off_waits_for_the_next_turn()
    {
        StartGame(2);
        Act();
        play.ChangeSettings(true, 2, now);
        Assert.Equal(120, See(Tv).Turn!.Seconds);
        Do(Move.GotIt, Rival);
        Act();
        Assert.Null(See(Tv).Turn!.Seconds);
        Do(Move.GotIt, Rival);
        Assert.Equal((2, 1), (play.Score(Team.Red), play.Score(Team.Blue)));
    }

    [Fact]
    public void Fewer_turns_still_gives_both_teams_the_same_number()
    {
        StartGame(1);
        for (var i = 0; i < 2; i++)
        {
            Act();
            Do(Move.GotIt, Rival);
        }

        Act();
        play.ChangeSettings(false, 1, now); // Red already plays its second turn, so blue gets one too.
        Assert.Equal(2, play.Game.TurnsPerTeam);
        Do(Move.GotIt, Rival);
        Assert.Equal(Team.Blue, play.Turn!.Team);
    }

    [Fact]
    public void A_game_ended_before_its_first_turn_does_not_count()
    {
        StartGame(1);
        Act();
        play.End(now);
        Assert.Equal((false, null), (play.Game.Counted, play.Turn));
        StartGame(1);
        Act();
        Do(Move.GotIt, Rival);
        play.End(now);
        Assert.True(play.Game.Counted);
    }

    [Theory]
    [InlineData(Language.Tamil)]
    [InlineData(Language.English)]
    public void The_main_list_is_clean(Language language)
    {
        var list = MainList.Read(language).ToList();
        Assert.True(list.Count >= 150);
        Assert.Equal(list.Count, list.Distinct().Count());
        Assert.All(list, m => Assert.True(m.Title.Length is > 0 and <= Movie.MaxTitle && m.Letters.Length > 0 && m.Year is > 1930 and < 2030, m.Title));
    }

    /// <summary>What RoomState does after each change: the next movie of the same turn comes at once.</summary>
    private void DealNext()
    {
        if (play.WantsNextMovie)
        {
            play.Deal(new Movie { Id = Guid.NewGuid(), Title = "Film" }, now);
        }
    }

    private void Rapid(Move move, Sender sender, Guid? movie = null)
    {
        Assert.True(Do(move, sender, movie: movie));
        DealNext();
    }

    [Fact]
    public void Rapid_fire_gives_one_movie_after_another_until_the_time_is_up()
    {
        StartGame(3);
        Act();
        var first = play.Movie!.Id;
        Wait(20);
        Rapid(Move.GotIt, Rival);
        Rapid(Move.GotIt, Rival, first); // A second referee taps for the same movie.
        Assert.Equal((Stage.Acting, 1, 20000), (See(Tv).Turn!.Stage, play.Score(Team.Red), See(Tv).Turn!.UsedMs));

        Wait(30);
        Rapid(Move.GotIt, Rival);
        Assert.Equal((2, 30000), (See(Tv).Turn!.Guessed, play.Movies[1].TookMs));

        Wait(69);
        Assert.NotNull(play.Turn!.StartedAt);
        Wait(2);
        Assert.Equal((Team.Blue, 2, Result.TimeUp), (play.Turn!.Team, play.Score(Team.Red), play.Movies[2].Result));
        Assert.Equal((2, 3), (See(Tv).Last!.Points, See(Tv).Last!.Movies.Count));
    }

    [Fact]
    public void Rapid_fire_allows_two_passes()
    {
        StartGame(3);
        Act();
        foreach (var left in new[] { 1, 0, 0 })
        {
            Rapid(Move.Skip, Actor);
            Assert.Equal(left, See(Tv).Turn!.PassesLeft);
        }

        Assert.Equal((3, 0), (play.Movies.Count, play.Score(Team.Red)));
        Do(Move.Skip, Host); // The host still ends the whole turn.
        Assert.Equal(Team.Blue, play.Turn!.Team);
    }

    [Fact]
    public void A_host_who_acts_can_pass_on_a_movie_or_end_the_turn()
    {
        StartGame(3);
        Act();
        var both = Actor with { IsHost = true };
        Rapid(Move.Skip, both);
        Assert.Single(play.Turns);
        Assert.True(play.TryMove(Move.Skip, both, play.Turn!.Id, null, null, now));
        Assert.Equal(2, play.Turns.Count);
    }

    [Fact]
    public void In_rapid_fire_the_clock_waits_for_an_objection_and_then_runs_on()
    {
        StartGame(3);
        Act();
        Wait(50);
        Rapid(Move.TheyGotIt, Actor);
        Wait(4);
        Rapid(Move.GotIt, Rival); // A referee agrees early.
        Assert.Equal((Stage.Acting, 50000), (See(Tv).Turn!.Stage, See(Tv).Turn!.UsedMs));

        Rapid(Move.TheyGotIt, Actor);
        Wait(8); // Three seconds late: they are not taken from the actor.
        DealNext();
        Assert.Equal((Stage.Acting, 50000, 2), (See(Tv).Turn!.Stage, See(Tv).Turn!.UsedMs, play.Score(Team.Red)));
    }

    [Fact]
    public void Rapid_fire_without_timers_is_three_movies()
    {
        play = Play.Start(new Room { Id = Guid.NewGuid() }, [3], true, Team.Red, players, TimeSpan.FromSeconds(5), now);
        Act();
        Rapid(Move.GotIt, Rival);
        Rapid(Move.Skip, Actor);
        Assert.Equal(Team.Red, play.Turn!.Team);
        Rapid(Move.GotIt, Rival);
        Assert.Equal((Team.Blue, 2), (play.Turn!.Team, play.Score(Team.Red)));
        Assert.False(play.WantsNextMovie); // The next actor has to ask for theirs.
    }

    [Fact]
    public void The_host_takes_back_one_point_in_rapid_fire_without_stopping_it()
    {
        StartGame(3);
        Act();
        Rapid(Move.GotIt, Rival);
        var wrong = See(Tv).Turn!.LastGuessedId;
        Rapid(Move.GotIt, Rival);
        Assert.False(Do(Move.Undo, Rival, movie: wrong));
        Rapid(Move.Undo, Host, wrong);
        Rapid(Move.Undo, Host, wrong);
        Assert.Equal((1, Stage.Acting, 2), (play.Score(Team.Red), See(Tv).Turn!.Stage, See(Tv).Turn!.PassesLeft));
    }

    [Fact]
    public void A_rapid_fire_turn_that_changes_hands_keeps_its_points_and_its_clock()
    {
        StartGame(2, 3);
        play.ChangeSettings(false, 1, now);
        for (var i = 0; i < 2; i++)
        {
            Act();
            Do(Move.Skip, Host);
        }

        Act();
        Wait(40);
        Rapid(Move.GotIt, Rival);
        Assert.True(Do(Move.GiveTo, Teammate, Teammate.Player));
        Assert.Equal((Stage.Ready, 40000, 1), (See(Tv).Turn!.Stage, See(Tv).Turn!.UsedMs, play.Score(Team.Red)));

        // It has results already, so the turn before it can no longer come back.
        Assert.False(See(Host).Last!.CanUndo);
        play.TryMove(Move.Undo, Host, play.LastTurn!.Id, null, null, now);
        play.ChangeSettings(false, 1, now);
        Act();
        Assert.Equal((Stage.Acting, 40000, 1), (See(Tv).Turn!.Stage, See(Tv).Turn!.UsedMs, play.Score(Team.Red)));
    }

    [Fact]
    public void When_the_list_runs_out_the_turn_ends()
    {
        StartGame(3);
        Act();
        Do(Move.GotIt, Rival);
        play.OutOfMovies(now);
        Assert.Equal((Team.Blue, 1), (play.Turn!.Team, play.Score(Team.Red)));
    }
}
