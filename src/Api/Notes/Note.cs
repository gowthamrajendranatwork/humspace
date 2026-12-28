namespace Api.Notes;

/// <summary>Sample feature. Replace it with your own, and keep the owner check.</summary>
public class Note
{
    public const int MaxTitle = 200;
    public const int MaxBody = 20_000;

    public Guid Id { get; private set; }
    public string OwnerId { get; private set; } = "";
    public string Title { get; private set; } = "";
    public string Body { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }

    private Note()
    {
    }

    public static Note Create(string ownerId, string title, string body, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        return new Note
        {
            Id = Guid.CreateVersion7(now),
            OwnerId = ownerId,
            Title = title.Trim(),
            Body = body.Trim(),
            CreatedAt = ToDatabasePrecision(now),
        };
    }

    // PostgreSQL keeps microseconds. Dropping the rest now means a saved note reads back exactly the same.
    private static DateTimeOffset ToDatabasePrecision(DateTimeOffset time) =>
        time.ToUniversalTime().AddTicks(-(time.Ticks % TimeSpan.TicksPerMicrosecond));
}
