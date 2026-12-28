using System.Security.Claims;
using Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Api.Accounts;

/// <summary>Who is signed in, and what they may do.</summary>
public class CurrentAccount(AppDbContext db, IConfiguration configuration, TimeProvider clock)
{
    /// <summary>
    /// Creates the account on first sign-in and keeps the name and email up to date. It also locks the account's row,
    /// so inside a transaction, two requests from the same host wait for each other.
    /// </summary>
    public async Task<Account> LoadAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        var subject = SubjectOf(user);
        var name = Shorten(user.FindFirstValue("name"), Account.MaxName);
        var email = Shorten(user.FindFirstValue("email"), Account.MaxEmail);
        var now = clock.GetUtcNow();
        var rows = await db.Accounts.FromSql($"""
            insert into accounts (id, subject, name, email, kind, disabled, created_at)
            values ({Guid.CreateVersion7(now)}, {subject}, {name}, {email}, 'Guest', false, {now})
            on conflict (subject) do update set
                name = coalesce(nullif(excluded.name, ''), accounts.name),
                email = coalesce(nullif(excluded.email, ''), accounts.email)
            returning *
            """).ToListAsync(ct);
        return rows.Single();
    }

    /// <summary>The owner is named in the settings, not in the database, so nobody can become owner by changing a row.</summary>
    public bool IsOwner(ClaimsPrincipal user) =>
        user.FindFirstValue("email") is { Length: > 0 } email &&
        (configuration["Owner:Emails"] ?? "")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Contains(email, StringComparer.OrdinalIgnoreCase);

    public static string SubjectOf(ClaimsPrincipal user) =>
        user.FindFirstValue("sub") ?? throw new InvalidOperationException("The access policy guarantees a sub claim.");

    private static string Shorten(string? text, int max) => text is null ? "" : text.Length <= max ? text : text[..max];
}
