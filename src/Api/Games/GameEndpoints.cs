using System.ComponentModel.DataAnnotations;
using Api.Accounts;
using Api.Data;
using Api.Movies;
using Api.Platform;
using Api.Rooms;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Api.Games;

public record StartGame([property: Required, MinLength(1), MaxLength(5)] int[] Rounds, bool TimersOff);

public record GameSettings(bool TimersOff, [property: Range(1, Room.MaxPlayers)] int TurnsPerTeam);

/// <param name="MovieId">The movie this move is about. A move for a movie that is already decided changes nothing.</param>
/// <param name="PlayerId">Who acts instead, for GiveTo.</param>
public record MakeMove([property: Required] Move? Move, Guid? MovieId, Guid? PlayerId);

public static class GameEndpoints
{
    public static void MapGames(this WebApplication app)
    {
        var game = app.MapGroup("/api/rooms/{code}/game");
        game.MapPost("/", StartAsync);
        game.MapPut("/", SettingsAsync);
        game.MapDelete("/", EndAsync);
        game.MapPost("/turns/{turnId:guid}", MoveAsync).AllowAnonymous();
    }

    /// <summary>Starts a game, or returns the one that is already running, so a second tap does no harm.</summary>
    private static async Task<Results<Ok<RoomView>, NotFound, ForbidHttpResult, Conflict, StatusCodeHttpResult>> StartAsync(
        string code, StartGame input, HttpContext http, AppDbContext db, RoomState rooms, CurrentAccount current, Device device,
        TimeProvider clock, IConfiguration configuration, CancellationToken ct)
    {
        var chosen = input.Rounds.Distinct().ToList();
        if (chosen.Any(n => Round.All.All(r => r.Number != n)))
        {
            return TypedResults.Conflict();
        }

        return await rooms.ChangeAsync(code, async Task<Results<Ok<RoomView>, NotFound, ForbidHttpResult, Conflict, StatusCodeHttpResult>> (room, last) =>
        {
            var sender = await rooms.WhoAsync(room, device.Find(http), http.User, ct);
            if (!sender.IsHost)
            {
                return TypedResults.NotFound();
            }

            if (last is null or { Game.EndedAt: not null })
            {
                // This locks the account until the end, so two rooms of one host cannot both use the last game.
                var account = await current.LoadAsync(http.User, ct);
                if (!account.MayHost(current.IsOwner(http.User)))
                {
                    return TypedResults.Forbid();
                }

                var players = await rooms.PresentAsync(room, ct);
                if (await rooms.GamesLeftAsync(room.HostId, http.User, ct) == 0 || Enum.GetValues<Team>().Any(t => players.All(p => p.Team != t)))
                {
                    return TypedResults.Conflict();
                }

                // Running games are never cut off. A new one has to wait.
                if (await rooms.StillOpen().CountAsync(r => db.Games.Any(g => g.RoomId == r.Id && g.EndedAt == null), ct) >= configuration.GetValue("Games:MaxAtOnce", 100))
                {
                    return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
                }

                var now = clock.GetUtcNow();
                var first = last?.Game.FirstTeam == Team.Red ? Team.Blue : Team.Red;
                rooms.Begin(Play.Start(room, chosen, input.TimersOff, first, players, now));

                // Room to finish: the room must not close in the middle of this game.
                room.ClosesAt = room.ClosesAt < now + Room.TimeForAGame ? now + Room.TimeForAGame : room.ClosesAt;
            }

            return TypedResults.Ok(await rooms.SaveAndViewAsync(room, sender, http.User, ct));
        }, () => TypedResults.NotFound(), ct);
    }

    private static Task<Results<Ok<RoomView>, NotFound>> SettingsAsync(
        string code, GameSettings input, HttpContext http, RoomState rooms, Device device, TimeProvider clock, CancellationToken ct) =>
        HostChangeAsync(code, http, rooms, device, play => play.ChangeSettings(input.TimersOff, input.TurnsPerTeam, clock.GetUtcNow()), ct);

    private static Task<Results<Ok<RoomView>, NotFound>> EndAsync(
        string code, HttpContext http, RoomState rooms, Device device, TimeProvider clock, CancellationToken ct) =>
        HostChangeAsync(code, http, rooms, device, play => play.End(clock.GetUtcNow()), ct);

    private static Task<Results<Ok<RoomView>, NotFound>> HostChangeAsync(
        string code, HttpContext http, RoomState rooms, Device device, Action<Play> change, CancellationToken ct) =>
        rooms.ChangeAsync(code, async Task<Results<Ok<RoomView>, NotFound>> (room, play) =>
        {
            var sender = await rooms.WhoAsync(room, device.Find(http), http.User, ct);
            if (!sender.IsHost || play is null)
            {
                return TypedResults.NotFound();
            }

            if (play.Game.EndedAt is null)
            {
                change(play);
            }

            return TypedResults.Ok(await rooms.SaveAndViewAsync(room, sender, http.User, ct));
        }, () => TypedResults.NotFound(), ct);

    /// <summary>
    /// Everything that happens in a turn. A move that comes too late, or twice, returns the current state like any
    /// other, so phones never have to handle a race.
    /// </summary>
    private static Task<Results<Ok<RoomView>, NotFound, ForbidHttpResult, Conflict>> MoveAsync(
        string code, Guid turnId, MakeMove input, HttpContext http, AppDbContext db, RoomState rooms, Device device, TimeProvider clock, CancellationToken ct) =>
        rooms.ChangeAsync(code, async Task<Results<Ok<RoomView>, NotFound, ForbidHttpResult, Conflict>> (room, play) =>
        {
            var move = input.Move!.Value;
            var sender = await rooms.WhoAsync(room, device.Find(http), http.User, ct);
            if (play is null)
            {
                return TypedResults.NotFound();
            }

            if (play.WantsMovie(move, sender, turnId))
            {
                if (await PickAsync(db, room, ct) is not { } movie)
                {
                    return TypedResults.Conflict();
                }

                play.Deal(movie, clock.GetUtcNow());
            }
            else
            {
                var to = input.PlayerId is { } id ? (await rooms.PresentAsync(room, ct)).SingleOrDefault(p => p.Id == id) : null;
                if (!play.TryMove(move, sender, turnId, input.MovieId, to, clock.GetUtcNow()))
                {
                    return TypedResults.Forbid();
                }
            }

            return TypedResults.Ok(await rooms.SaveAndViewAsync(room, sender, http.User, ct));
        }, () => TypedResults.NotFound(), ct);

    private static Task<Movie?> PickAsync(AppDbContext db, Room room, CancellationToken ct) =>
        db.Movies.Where(m => m.Listed && !db.TurnMovies.Any(t => t.RoomId == room.Id && t.MovieId == m.Id))
            .OrderBy(_ => EF.Functions.Random())
            .FirstOrDefaultAsync(ct);
}
