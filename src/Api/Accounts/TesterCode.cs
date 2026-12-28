using System.Security.Cryptography;
using System.Text;

namespace Api.Accounts;

/// <summary>Turns an account into a tester. The code itself is shown once and never stored.</summary>
public class TesterCode
{
    public const int MaxLabel = 60;

    // No vowels, so a code never spells a word. No 0, 1, L or O, which look alike.
    private const string Letters = "BCDFGHJKMNPQRSTVWXZ23456789";
    private const int Length = 8;

    public Guid Id { get; init; }
    public byte[] Hash { get; init; } = [];
    public string Label { get; init; } = "";
    public int MaxUses { get; init; }
    public int Uses { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; set; }

    public static (TesterCode Code, string Text) Create(string label, int maxUses, DateTimeOffset now, TimeSpan validFor)
    {
        var text = RandomNumberGenerator.GetString(Letters, Length);
        var code = new TesterCode
        {
            Id = Guid.CreateVersion7(now),
            Hash = HashOf(text),
            Label = label.Trim(),
            MaxUses = maxUses,
            CreatedAt = now,
            ExpiresAt = now + validFor,
        };
        return (code, $"{text[..4]}-{text[4..]}");
    }

    /// <summary>
    /// People type codes in lower case and forget the dash. A plain hash is enough, because the code is random:
    /// there is no list of likely ones to try.
    /// </summary>
    public static byte[] HashOf(string text) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant()));

    public bool CanBeUsed(DateTimeOffset now) => Uses < MaxUses && now < ExpiresAt;
}

/// <summary>One account using one code. The key allows each pair only once.</summary>
public class TesterCodeUse
{
    public Guid CodeId { get; init; }
    public Guid AccountId { get; init; }
    public DateTimeOffset UsedAt { get; init; }
}
