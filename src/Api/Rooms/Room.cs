using System.Security.Cryptography;
using Api.Movies;

namespace Api.Rooms;

public enum Team
{
    Red,
    Blue,
}

/// <summary>One party. It lasts the evening and holds many games.</summary>
public class Room
{
    public const int CodeLength = 4;
    public const int MaxPlayers = 30;
    public const int MaxOpenForOneHost = 3;

    // No vowels, so a code never spells a word.
    private const string Letters = "BCDFGHJKLMNPQRSTVWXZ";

    /// <summary>For clean-up, not for selling: a break to look after children must not cost anyone a game.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    /// <summary>A room stays open at least this long after a game starts.</summary>
    public static readonly TimeSpan TimeForAGame = TimeSpan.FromHours(3);

    /// <summary>Names are personal, so they go soon after the party.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(7);

    public Guid Id { get; init; }
    public Guid HostId { get; init; }
    public string Code { get; init; } = "";
    public DateTimeOffset OpenedAt { get; init; }
    public DateTimeOffset ClosesAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>Goes up with every change, so a device can ask "anything newer than 41?".</summary>
    public long Version { get; set; }

    /// <summary>One for everybody, because mixing them confuses people. It can change between games.</summary>
    public Language Language { get; set; }

    /// <summary>When the clock of the running game changes something by itself, such as "time is up". See Play.Settle.</summary>
    public DateTimeOffset? DueAt { get; set; }

    public static Room Open(Guid hostId, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        HostId = hostId,
        Code = RandomNumberGenerator.GetString(Letters, CodeLength),
        OpenedAt = now,
        ClosesAt = now + Lifetime,
        Version = 1,
    };
}

/// <summary>One device in one room.</summary>
public class Player
{
    public const int MaxName = 20;

    public Guid Id { get; init; }
    public Guid RoomId { get; init; }
    public Guid DeviceId { get; init; }
    public string Name { get; set; } = "";
    public Team Team { get; set; }

    /// <summary>Skipped when the game suggests who acts next.</summary>
    public bool OnBreak { get; set; }

    /// <summary>How often they acted this evening. Whoever acted least is next.</summary>
    public int Acts { get; set; }
    public DateTimeOffset JoinedAt { get; init; }

    /// <summary>Set when they leave or the host removes them. Joining again clears it.</summary>
    public DateTimeOffset? LeftAt { get; set; }
}
