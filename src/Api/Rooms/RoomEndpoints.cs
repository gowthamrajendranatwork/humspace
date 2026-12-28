using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Api.Accounts;
using Api.Data;
using Api.Platform;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Api.Rooms;

public record OpenRoom(string Code, DateTimeOffset ClosesAt);

public record PlayerView(Guid Id, string Name, Team Team);

/// <summary>What one device may see. Each device gets its own, so a secret can never reach the wrong phone.</summary>
public record RoomView(string Code, long Version, DateTimeOffset ClosesAt, IReadOnlyList<PlayerView> Players, Guid? Me, bool IsHost);

public record Join(
    [property: Required, StringLength(Player.MaxName), RegularExpression(@".*\S.*")] string Name,
    [property: Required] Team? Team);

public static class RoomEndpoints
{
    public static void MapRooms(this WebApplication app)
    {
        var rooms = app.MapGroup("/api/rooms");
        rooms.MapGet("/", MineAsync);
        rooms.MapPost("/", OpenAsync);
        rooms.MapDelete("/{code}", CloseAsync);

        // Players and the TV never sign in.
        rooms.MapGet("/{code}", ViewAsync).AllowAnonymous();
        rooms.MapPut("/{code}/me", JoinAsync).AllowAnonymous();
        rooms.MapDelete("/{code}/players/{id:guid}", RemoveAsync).AllowAnonymous();
    }

    private static async Task<IEnumerable<OpenRoom>> MineAsync(ClaimsPrincipal user, AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var subject = CurrentAccount.SubjectOf(user);
        var mine = await StillOpen(db, clock.GetUtcNow())
            .Where(r => db.Accounts.Any(a => a.Id == r.HostId && a.Subject == subject))
            .OrderByDescending(r => r.OpenedAt)
            .ToListAsync(ct);
        return mine.Select(r => new OpenRoom(r.Code, r.ClosesAt));
    }

    private static async Task<Results<Ok<OpenRoom>, ForbidHttpResult, Conflict>> OpenAsync(
        ClaimsPrincipal user, AppDbContext db, CurrentAccount current, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();

        // Closing ended rooms frees their codes. Deleting old ones takes their players' names with them.
        await db.Rooms.Where(r => r.ClosedAt == null && r.ClosesAt <= now).ExecuteUpdateAsync(r => r.SetProperty(x => x.ClosedAt, x => x.ClosesAt), ct);
        await db.Rooms.Where(r => r.ClosesAt < now - Room.KeptFor).ExecuteDeleteAsync(ct);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await db.InTransactionAsync(async Task<Results<Ok<OpenRoom>, ForbidHttpResult, Conflict>> () =>
                {
                    var account = await current.LoadAsync(user, ct);
                    if (!account.MayHost(current.IsOwner(user)))
                    {
                        return TypedResults.Forbid();
                    }

                    if (await StillOpen(db, now).CountAsync(r => r.HostId == account.Id, ct) >= Room.MaxOpenForOneHost)
                    {
                        return TypedResults.Conflict();
                    }

                    var room = Room.Open(account.Id, now);
                    db.Rooms.Add(room);
                    await db.SaveChangesAsync(ct);
                    return TypedResults.Ok(new OpenRoom(room.Code, room.ClosesAt));
                }, ct);
            }
            catch (DbUpdateException e) when (attempt < 5 && e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Another open room has this code. Try a new one.
            }
        }
    }

    private static async Task<Results<NoContent, NotFound>> CloseAsync(string code, ClaimsPrincipal user, AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var subject = CurrentAccount.SubjectOf(user);
        var closed = await StillOpen(db, now)
            .Where(r => r.Code == Clean(code) && db.Accounts.Any(a => a.Id == r.HostId && a.Subject == subject))
            .ExecuteUpdateAsync(r => r.SetProperty(x => x.ClosedAt, now), ct);
        return closed == 1 ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<RoomView>, NoContent, NotFound, StatusCodeHttpResult>> ViewAsync(
        string code, long? since, HttpContext http, AppDbContext db, Device device, Guesses guesses, TimeProvider clock, CancellationToken ct)
    {
        var deviceId = device.FindOrIssue(http);
        var room = await StillOpen(db, clock.GetUtcNow()).AsNoTracking().SingleOrDefaultAsync(r => r.Code == Clean(code), ct);
        var view = room is null ? null : await ViewOfAsync(room, deviceId, http.User, db, ct);

        // Someone who tries many codes learns nothing more, not even from a right one. People already in the room do not notice.
        if (view is null or { Me: null, IsHost: false } && guesses.UsedUp(http))
        {
            return TypedResults.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        if (view is null)
        {
            guesses.Missed(http);
            return TypedResults.NotFound();
        }

        return view.Version == since ? TypedResults.NoContent() : TypedResults.Ok(view);
    }

    /// <summary>Joins, renames or changes team. Sending it twice changes nothing, so a phone can safely try again.</summary>
    private static async Task<Results<Ok<RoomView>, NotFound, Conflict>> JoinAsync(
        string code, Join input, HttpContext http, AppDbContext db, Device device, Guesses guesses, TimeProvider clock, CancellationToken ct)
    {
        var deviceId = device.FindOrIssue(http);
        var result = await db.InTransactionAsync(async Task<Results<Ok<RoomView>, NotFound, Conflict>> () =>
        {
            if (await LockAsync(db, code, clock.GetUtcNow(), ct) is not { } room)
            {
                return TypedResults.NotFound();
            }

            var player = await db.Players.SingleOrDefaultAsync(p => p.RoomId == room.Id && p.DeviceId == deviceId, ct);
            if (player is null or { LeftAt: not null } &&
                await db.Players.CountAsync(p => p.RoomId == room.Id && p.LeftAt == null, ct) >= Room.MaxPlayers)
            {
                return TypedResults.Conflict();
            }

            if (player is null)
            {
                player = new Player { Id = Guid.CreateVersion7(clock.GetUtcNow()), RoomId = room.Id, DeviceId = deviceId, JoinedAt = clock.GetUtcNow() };
                db.Players.Add(player);
            }

            player.Name = input.Name.Trim();
            player.Team = input.Team!.Value;
            player.LeftAt = null;
            await SaveAsync(db, room, ct);
            return TypedResults.Ok(await ViewOfAsync(room, deviceId, http.User, db, ct));
        }, ct);

        if (result.Result is NotFound)
        {
            guesses.Missed(http);
        }

        return result;
    }

    /// <summary>The host can remove anyone. A player can remove themselves.</summary>
    private static Task<Results<NoContent, NotFound>> RemoveAsync(
        string code, Guid id, HttpContext http, AppDbContext db, Device device, TimeProvider clock, CancellationToken ct) =>
        db.InTransactionAsync(async Task<Results<NoContent, NotFound>> () =>
        {
            if (await LockAsync(db, code, clock.GetUtcNow(), ct) is not { } room ||
                await db.Players.SingleOrDefaultAsync(p => p.RoomId == room.Id && p.Id == id, ct) is not { } player ||
                (player.DeviceId != device.Find(http) && !await IsHostAsync(room, http.User, db, ct)))
            {
                return TypedResults.NotFound();
            }

            player.LeftAt ??= clock.GetUtcNow();
            await SaveAsync(db, room, ct);
            return TypedResults.NoContent();
        }, ct);

    private static IQueryable<Room> StillOpen(AppDbContext db, DateTimeOffset now) =>
        db.Rooms.Where(r => r.ClosedAt == null && r.ClosesAt > now);

    /// <summary>Changes to one room take turns, so counts and rules checked after this line still hold when we save.</summary>
    private static async Task<Room?> LockAsync(AppDbContext db, string code, DateTimeOffset now, CancellationToken ct) =>
        (await db.Rooms.FromSql($"select * from rooms where code = {Clean(code)} and closed_at is null and closes_at > {now} for update").ToListAsync(ct))
            .SingleOrDefault();

    private static async Task SaveAsync(AppDbContext db, Room room, CancellationToken ct)
    {
        if (db.ChangeTracker.HasChanges())
        {
            room.Version++;
            await db.SaveChangesAsync(ct);
        }
    }

    // The room was read before its players. If someone joins in between, the device sees them now and hears about
    // the new version next time. The other order could hide a player until the next change.
    private static async Task<RoomView> ViewOfAsync(Room room, Guid deviceId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var players = await db.Players.AsNoTracking()
            .Where(p => p.RoomId == room.Id && p.LeftAt == null)
            .OrderBy(p => p.JoinedAt).ThenBy(p => p.Id)
            .ToListAsync(ct);
        return new(
            room.Code,
            room.Version,
            room.ClosesAt,
            [.. players.Select(p => new PlayerView(p.Id, p.Name, p.Team))],
            players.SingleOrDefault(p => p.DeviceId == deviceId)?.Id,
            await IsHostAsync(room, user, db, ct));
    }

    private static async Task<bool> IsHostAsync(Room room, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        user.FindFirstValue("sub") is { } subject && await db.Accounts.AnyAsync(a => a.Id == room.HostId && a.Subject == subject, ct);

    private static string Clean(string code) => code.Trim().ToUpperInvariant();
}
