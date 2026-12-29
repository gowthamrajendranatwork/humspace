using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Api.Accounts;
using Api.Data;
using Api.Games;
using Api.Movies;
using Api.Platform;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Api.Rooms;

public record OpenRoom(string Code, DateTimeOffset ClosesAt);

public record Join(
    [property: Required, StringLength(Player.MaxName), RegularExpression(@".*\S.*")] string Name,
    [property: Required] Team? Team);

public record Break(bool OnBreak);

public record ChooseLanguage([property: Required] Language? Language);

public static class RoomEndpoints
{
    public static void MapRooms(this WebApplication app)
    {
        var rooms = app.MapGroup("/api/rooms");
        rooms.MapGet("/", MineAsync);
        rooms.MapPost("/", OpenAsync);
        rooms.MapDelete("/{code}", CloseAsync);

        rooms.MapPut("/{code}/language", LanguageAsync);

        // Players and the TV never sign in.
        rooms.MapGet("/{code}", ViewAsync).AllowAnonymous();
        rooms.MapPut("/{code}/me", JoinAsync).AllowAnonymous();
        rooms.MapDelete("/{code}/players/{id:guid}", RemoveAsync).AllowAnonymous();
        rooms.MapPut("/{code}/players/{id:guid}/break", BreakAsync).AllowAnonymous();
    }

    private static Task<Results<Ok<RoomView>, NotFound, Conflict>> LanguageAsync(
        string code, ChooseLanguage input, HttpContext http, RoomState rooms, Device device, CancellationToken ct) =>
        rooms.ChangeAsync(code, async Task<Results<Ok<RoomView>, NotFound, Conflict>> (room, play) =>
        {
            var sender = await rooms.WhoAsync(room, device.Find(http), http.User, ct);
            if (!sender.IsHost)
            {
                return TypedResults.NotFound();
            }

            if (play is { Game.EndedAt: null })
            {
                return TypedResults.Conflict();
            }

            room.Language = input.Language!.Value;
            return TypedResults.Ok(await rooms.SaveAndViewAsync(room, sender, http.User, ct));
        }, () => TypedResults.NotFound(), ct);

    private static async Task<IEnumerable<OpenRoom>> MineAsync(ClaimsPrincipal user, AppDbContext db, RoomState rooms, CancellationToken ct)
    {
        var subject = CurrentAccount.SubjectOf(user);
        var mine = await rooms.StillOpen()
            .Where(r => db.Accounts.Any(a => a.Id == r.HostId && a.Subject == subject))
            .OrderByDescending(r => r.OpenedAt)
            .ToListAsync(ct);
        return mine.Select(r => new OpenRoom(r.Code, r.ClosesAt));
    }

    private static async Task<Results<Ok<OpenRoom>, ForbidHttpResult, Conflict>> OpenAsync(
        ClaimsPrincipal user, AppDbContext db, RoomState rooms, CurrentAccount current, TimeProvider clock, CancellationToken ct)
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

                    if (await rooms.StillOpen().CountAsync(r => r.HostId == account.Id, ct) >= Room.MaxOpenForOneHost)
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

    private static async Task<Results<NoContent, NotFound>> CloseAsync(string code, ClaimsPrincipal user, AppDbContext db, RoomState rooms, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var subject = CurrentAccount.SubjectOf(user);
        var closed = await rooms.StillOpen()
            .Where(r => r.Code == RoomState.Clean(code) && db.Accounts.Any(a => a.Id == r.HostId && a.Subject == subject))
            .ExecuteUpdateAsync(r => r.SetProperty(x => x.ClosedAt, now), ct);
        return closed == 1 ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<RoomView>, NoContent, NotFound, StatusCodeHttpResult>> ViewAsync(
        string code, long? since, HttpContext http, RoomState rooms, Device device, Guesses guesses, CancellationToken ct)
    {
        var deviceId = device.FindOrIssue(http);
        var room = await rooms.FindAsync(code, ct);
        var sender = room is null ? null : await rooms.WhoAsync(room, deviceId, http.User, ct);

        // Someone who tries many codes learns nothing more, not even from a right one. People already in the room do not notice.
        if (sender is null or { Player: null, IsHost: false } && guesses.UsedUp(http))
        {
            return TypedResults.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        if (room is null || sender is null)
        {
            guesses.Missed(http);
            return TypedResults.NotFound();
        }

        return room.Version == since ? TypedResults.NoContent() : TypedResults.Ok(await rooms.ViewAsync(room, sender, http.User, ct));
    }

    /// <summary>Joins, renames or changes team. Sending it twice changes nothing, so a phone can safely try again.</summary>
    private static async Task<Results<Ok<RoomView>, NotFound, Conflict>> JoinAsync(
        string code, Join input, HttpContext http, AppDbContext db, RoomState rooms, Device device, Guesses guesses, TimeProvider clock, CancellationToken ct)
    {
        var deviceId = device.FindOrIssue(http);
        var team = input.Team!.Value;
        var result = await rooms.ChangeAsync(code, async Task<Results<Ok<RoomView>, NotFound, Conflict>> (room, play) =>
        {
            var player = await db.Players.SingleOrDefaultAsync(p => p.RoomId == room.Id && p.DeviceId == deviceId, ct);
            var isIn = player is { LeftAt: null };

            // During a game, nobody may take what they know to the other team. Leaving first does not help either.
            var switches = player is not null && player.Team != team;
            if ((switches && play?.Game.EndedAt is null && play is not null) ||
                (!isIn && await db.Players.CountAsync(p => p.RoomId == room.Id && p.LeftAt == null, ct) >= Room.MaxPlayers))
            {
                return TypedResults.Conflict();
            }

            if (!isIn || switches)
            {
                var teammates = await db.Players.Where(p => p.RoomId == room.Id && p.LeftAt == null && p.Team == team).ToListAsync(ct);
                var acts = Play.StartingActs(teammates);
                if (player is null)
                {
                    player = new Player { Id = Guid.CreateVersion7(clock.GetUtcNow()), RoomId = room.Id, DeviceId = deviceId, JoinedAt = clock.GetUtcNow() };
                    db.Players.Add(player);
                }

                if (switches)
                {
                    // What they queued moves with them, or they would later guess their own movies.
                    await db.QueuedMovies
                        .Where(q => q.RoomId == room.Id && q.PlayerId == player.Id && db.QueuedMovies.Any(o => o.RoomId == room.Id && o.Team == team && o.MovieId == q.MovieId))
                        .ExecuteDeleteAsync(ct);
                    await db.QueuedMovies.Where(q => q.RoomId == room.Id && q.PlayerId == player.Id).ExecuteUpdateAsync(q => q.SetProperty(x => x.Team, team), ct);
                }

                player.Acts = Math.Max(player.Acts, acts);
                player.OnBreak = false;
            }

            player!.Name = input.Name.Trim();
            player.Team = team;
            player.LeftAt = null;
            return TypedResults.Ok(await rooms.SaveAndViewAsync(room, new Sender(player, await rooms.IsHostAsync(room, http.User, ct)), http.User, ct));
        }, () => TypedResults.NotFound(), ct);

        if (result.Result is NotFound)
        {
            guesses.Missed(http);
        }

        return result;
    }

    /// <summary>The host can remove anyone. A player can remove themselves.</summary>
    private static Task<Results<NoContent, NotFound>> RemoveAsync(
        string code, Guid id, HttpContext http, AppDbContext db, RoomState rooms, Device device, TimeProvider clock, CancellationToken ct) =>
        rooms.ChangeAsync(code, async Task<Results<NoContent, NotFound>> (room, _) =>
        {
            if (await db.Players.SingleOrDefaultAsync(p => p.RoomId == room.Id && p.Id == id, ct) is not { } player ||
                (player.DeviceId != device.Find(http) && !await rooms.IsHostAsync(room, http.User, ct)))
            {
                return TypedResults.NotFound();
            }

            player.LeftAt ??= clock.GetUtcNow();
            await rooms.SaveAsync(room, ct);
            return TypedResults.NoContent();
        }, () => TypedResults.NotFound(), ct);

    /// <summary>For looking after children, or the kitchen. A teammate or the host can also do it for someone who forgot.</summary>
    private static Task<Results<NoContent, NotFound>> BreakAsync(
        string code, Guid id, Break input, HttpContext http, AppDbContext db, RoomState rooms, Device device, CancellationToken ct) =>
        rooms.ChangeAsync(code, async Task<Results<NoContent, NotFound>> (room, _) =>
        {
            var sender = await rooms.WhoAsync(room, device.Find(http), http.User, ct);
            if (await db.Players.SingleOrDefaultAsync(p => p.RoomId == room.Id && p.Id == id && p.LeftAt == null, ct) is not { } player ||
                (sender.Player?.Team != player.Team && !sender.IsHost))
            {
                return TypedResults.NotFound();
            }

            if (player.OnBreak && !input.OnBreak)
            {
                // Like a newcomer: soon their turn, but not several in a row.
                var others = await db.Players.Where(p => p.RoomId == room.Id && p.Team == player.Team && p.LeftAt == null && !p.OnBreak).ToListAsync(ct);
                player.Acts = Math.Max(player.Acts, Play.StartingActs(others));
            }

            player.OnBreak = input.OnBreak;
            await rooms.SaveAsync(room, ct);
            return TypedResults.NoContent();
        }, () => TypedResults.NotFound(), ct);
}
