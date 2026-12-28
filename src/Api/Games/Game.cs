using Api.Rooms;

namespace Api.Games;

/// <summary>
/// The twist of a round, as settings. A new round of the same kind needs a line here and no new screens.
/// </summary>
/// <param name="Seconds">Time for one turn. Without it, the turn lasts until someone ends it.</param>
/// <param name="BonusSeconds">A guess before this many seconds earns one point more.</param>
/// <param name="ManyMovies">The same actor gets the next movie at once, until the time is up.</param>
/// <param name="Passes">How many of those movies the actor may give up on.</param>
public record Round(int Number, int? Seconds, int BonusSeconds, bool ManyMovies = false, int Passes = 0)
{
    /// <summary>What an actor gets in a round with many movies when the timers are off.</summary>
    public const int MoviesWithoutTimer = 3;

    public static readonly IReadOnlyList<Round> All = [new(1, null, 0), new(2, 120, 60), new(3, 120, 0, true, 2)];

    public static Round Get(int number) => All.Single(r => r.Number == number);
}

/// <summary>One set of rounds with its own score. A room holds many.</summary>
public class Game
{
    public Guid Id { get; init; }

    /// <summary>Empty once the room is deleted. The game stays without names, to count what a host used.</summary>
    public Guid? RoomId { get; init; }
    public Guid HostId { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>True once a turn has finished. Until then, the game costs the host nothing.</summary>
    public bool Counted { get; set; }
    public Team FirstTeam { get; init; }

    /// <summary>The rounds the host chose, such as [1, 2].</summary>
    public int[] Rounds { get; init; } = [];
    public int Round { get; set; }

    /// <summary>For each team, in this round. The host can lower it.</summary>
    public int TurnsPerTeam { get; set; }
    public bool TimersOff { get; set; }
}

/// <summary>A turn belongs to a team. Who acts can change until the movie is shown.</summary>
public class Turn
{
    public Guid Id { get; init; }
    public Guid GameId { get; init; }

    /// <summary>Counts through the whole game.</summary>
    public int Number { get; init; }
    public int Round { get; init; }
    public Team Team { get; init; }
    public Guid? ActorId { get; set; }

    /// <summary>The time limit, fixed when acting starts. Empty means no limit.</summary>
    public int? Seconds { get; set; }

    /// <summary>When acting first started. Empty while the actor gets ready.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>
    /// The clock: time used before it last stopped, and since when it has been running. An empty RunningSince means
    /// it stands still, because of a pause or because the actor said "They got it!".
    /// </summary>
    public int UsedMs { get; set; }
    public DateTimeOffset? RunningSince { get; set; }

    /// <summary>When the actor said "They got it!". It counts unless someone objects in time.</summary>
    public DateTimeOffset? ClaimedAt { get; set; }

    /// <summary>The movie can be swapped once.</summary>
    public bool Swapped { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }

    public int UsedAt(DateTimeOffset now) => UsedMs + (RunningSince is { } since ? (int)Math.Max(0, (now - since).TotalMilliseconds) : 0);
}

public enum Result
{
    Guessed,
    TimeUp,

    /// <summary>The actor or the host gave up on it.</summary>
    Skipped,

    /// <summary>Changed for another before acting started.</summary>
    Swapped,

    /// <summary>The actor had to stop after seeing it.</summary>
    Cancelled,
}

public enum Decider
{
    Rivals,
    Actor,
    Host,
    Clock,
}

/// <summary>A movie dealt in a turn. The score is added up from these, so it cannot disagree with them.</summary>
public class TurnMovie
{
    public Guid Id { get; init; }

    /// <summary>For the rule that no movie comes twice in one room.</summary>
    public Guid? RoomId { get; init; }
    public Guid TurnId { get; set; }
    public Guid MovieId { get; init; }
    public string Title { get; init; } = "";
    public DateTimeOffset DealtAt { get; init; }

    /// <summary>The clock of the turn when this movie came. More than zero only for the later movies of one turn.</summary>
    public int FromMs { get; init; }
    public Result? Result { get; set; }
    public Decider? DecidedBy { get; set; }
    public int Points { get; set; }

    /// <summary>How long the team needed. Later, this shows how hard a movie is.</summary>
    public int? TookMs { get; set; }
}
