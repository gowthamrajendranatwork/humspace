using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Api.Data;
using Api.Platform;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Api.Accounts;

public record AccountView(string Name, bool CanHost, bool IsOwner);

public record UseCode([property: Required, StringLength(40, MinimumLength = 1)] string Code);

public record CreateCode(
    [property: Required, StringLength(TesterCode.MaxLabel), RegularExpression(@".*\S.*")] string Label,
    [property: Range(1, 500)] int MaxUses,
    [property: Range(1, 365)] int DaysValid);

public record CodeView(Guid Id, string Label, int Uses, int MaxUses, DateTimeOffset ExpiresAt, bool Works);

/// <summary>The only time the code itself leaves the server.</summary>
public record NewCode(string Code, CodeView Details);

public record HostView(Guid Id, string Name, string Email, AccountKind Kind, bool Disabled, DateTimeOffset CreatedAt);

public record ChangeHost([property: Required] AccountKind? Kind, bool Disabled);

public static class AccountEndpoints
{
    public static void MapAccounts(this WebApplication app)
    {
        app.MapGet("/api/account", async (ClaimsPrincipal user, CurrentAccount current, CancellationToken ct) =>
            View(await current.LoadAsync(user, ct), user, current));

        app.MapPost("/api/account/code", UseCodeAsync);

        var owner = app.MapGroup("/api/owner").AddEndpointFilter(async (context, next) =>
            context.HttpContext.RequestServices.GetRequiredService<CurrentAccount>().IsOwner(context.HttpContext.User)
                ? await next(context)
                : TypedResults.Forbid());

        owner.MapGet("/hosts", async (AppDbContext db, CancellationToken ct) =>
            (await db.Accounts.AsNoTracking().OrderByDescending(a => a.CreatedAt).Take(500).ToListAsync(ct)).Select(View));

        owner.MapPut("/hosts/{id:guid}", async Task<Results<Ok<HostView>, NotFound>> (Guid id, ChangeHost input, AppDbContext db, CancellationToken ct) =>
        {
            if (await db.Accounts.SingleOrDefaultAsync(a => a.Id == id, ct) is not { } account)
            {
                return TypedResults.NotFound();
            }

            account.Kind = input.Kind!.Value;
            account.Disabled = input.Disabled;
            await db.SaveChangesAsync(ct);
            return TypedResults.Ok(View(account));
        });

        owner.MapGet("/codes", async (AppDbContext db, TimeProvider clock, CancellationToken ct) =>
            (await db.TesterCodes.AsNoTracking().OrderByDescending(c => c.CreatedAt).Take(500).ToListAsync(ct)).Select(c => View(c, clock.GetUtcNow())));

        owner.MapPost("/codes", async (CreateCode input, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var (code, text) = TesterCode.Create(input.Label, input.MaxUses, clock.GetUtcNow(), TimeSpan.FromDays(input.DaysValid));
            db.TesterCodes.Add(code);
            await db.SaveChangesAsync(ct);
            return TypedResults.Ok(new NewCode(text, View(code, clock.GetUtcNow())));
        });

        // Ends the code now. People who already used it stay testers.
        owner.MapDelete("/codes/{id:guid}", async Task<Results<NoContent, NotFound>> (Guid id, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var now = clock.GetUtcNow();
            return await db.TesterCodes.Where(c => c.Id == id)
                .ExecuteUpdateAsync(c => c.SetProperty(x => x.ExpiresAt, x => x.ExpiresAt < now ? x.ExpiresAt : now), ct) == 1
                ? TypedResults.NoContent()
                : TypedResults.NotFound();
        });
    }

    private static async Task<Results<Ok<AccountView>, NotFound, StatusCodeHttpResult>> UseCodeAsync(
        UseCode input, HttpContext http, AppDbContext db, CurrentAccount current, Guesses guesses, TimeProvider clock, CancellationToken ct)
    {
        if (guesses.UsedUp(http))
        {
            return TypedResults.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        var hash = TesterCode.HashOf(input.Code);
        var account = await db.InTransactionAsync(async () =>
        {
            var account = await current.LoadAsync(http.User, ct);

            // The lock makes people who use the same code at the same moment take turns, so the limit holds.
            var code = (await db.TesterCodes.FromSql($"select * from tester_codes where hash = {hash} for update").ToListAsync(ct)).SingleOrDefault();
            if (code is null)
            {
                return null;
            }

            // Sending the same code twice, for example after a lost reply, counts once.
            if (!await db.TesterCodeUses.AnyAsync(u => u.CodeId == code.Id && u.AccountId == account.Id, ct))
            {
                if (!code.CanBeUsed(clock.GetUtcNow()))
                {
                    return null;
                }

                code.Uses++;
                account.Kind = AccountKind.Tester;
                db.TesterCodeUses.Add(new TesterCodeUse { CodeId = code.Id, AccountId = account.Id, UsedAt = clock.GetUtcNow() });
                await db.SaveChangesAsync(ct);
            }

            return account;
        }, ct);

        if (account is null)
        {
            guesses.Missed(http);
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(View(account, http.User, current));
    }

    private static AccountView View(Account account, ClaimsPrincipal user, CurrentAccount current)
    {
        var isOwner = current.IsOwner(user);
        return new(account.Name, account.MayHost(isOwner), isOwner);
    }

    private static HostView View(Account a) => new(a.Id, a.Name, a.Email, a.Kind, a.Disabled, a.CreatedAt);

    private static CodeView View(TesterCode c, DateTimeOffset now) => new(c.Id, c.Label, c.Uses, c.MaxUses, c.ExpiresAt, c.CanBeUsed(now));
}
