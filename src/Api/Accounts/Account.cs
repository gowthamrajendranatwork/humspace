namespace Api.Accounts;

public enum AccountKind
{
    /// <summary>Signed in, but not invited to host yet.</summary>
    Guest,

    /// <summary>Invited by the owner. Hosts for free.</summary>
    Tester,
}

/// <summary>Someone who signed in to host. Players have no account.</summary>
public class Account
{
    public const int MaxName = 100;
    public const int MaxEmail = 320;
    public const int TesterGamesADay = 10;

    public Guid Id { get; init; }

    /// <summary>The sign-in provider's own ID for this person. Unlike an email address, it never changes.</summary>
    public string Subject { get; init; } = "";
    public string Name { get; init; } = "";
    public string Email { get; init; } = "";
    public AccountKind Kind { get; set; }
    public bool Disabled { get; set; }
    public DateTimeOffset CreatedAt { get; init; }

    public bool MayHost(bool isOwner) => isOwner || (Kind == AccountKind.Tester && !Disabled);
}
