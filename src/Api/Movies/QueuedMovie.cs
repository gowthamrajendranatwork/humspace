using Api.Rooms;

namespace Api.Movies;

/// <summary>A movie that one team keeps secret for the other team to act.</summary>
public class QueuedMovie
{
    /// <summary>Enough for an evening, and it stops one phone from filling the table.</summary>
    public const int MaxForOnePlayer = 20;

    public Guid Id { get; init; }
    public Guid RoomId { get; init; }

    /// <summary>The team that queued it. The other team acts it.</summary>
    public Team Team { get; init; }

    /// <summary>What the room played in then. It waits when the room changes to another language, and comes back with it.</summary>
    public Language Language { get; init; }
    public Guid PlayerId { get; init; }
    public Guid MovieId { get; init; }
}
