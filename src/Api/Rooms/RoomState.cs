using System.Security.Claims;
using Api.Accounts;
using Api.Data;
using Api.Games;
using Api.Movies;
using Microsoft.EntityFrameworkCore;

namespace Api.Rooms;

public record PlayerView(Guid Id, string Name, Team Team, bool OnBreak);

/// <summary>What one device may see. Each device gets its own, so a secret can never reach the wrong phone.</summary>
/// <param name="GamesLeft">Only for the host. Empty means no limit.</param>
public record RoomView(
    string Code, long Version, DateTimeOffset ClosesAt, IReadOnlyList<PlayerView> Players, Guid? Me, bool IsHost, int? GamesLeft, GameView? Game,
    IReadOnlyList<QueuedView> Queue, Language Language);

/// <summary>A movie this team keeps for the other team.</summary>
public record QueuedView(Guid Id, string Title, bool Mine);

/// <summary>Finds, locks, changes and shows a room with its game.</summary>
public class RoomState(AppDbContext db, TimeProvider clock, CurrentAccount accounts, IConfiguration configuration)
{
    /// <summary>One setting for the whole site, in appsettings.json. Hosts have enough to choose.</summary>
    public TimeSpan TimeToObject { get; } = TimeSpan.FromSeconds(configuration.GetValue("Games:SecondsToObject", 5));
    private Play? play;

    public static string Clean(string code) => code.Trim().ToUpperInvariant();

    public IQueryable<Room> StillOpen()
    {
        var now = clock.GetUtcNow();
        return db.Rooms.Where(r => r.ClosedAt == null && r.ClosesAt > now);
    }

    /// <summary>Reads a room. If its clock ran out since the last request, records that first.</summary>
    public async Task<Room?> FindAsync(string code, CancellationToken ct)
    {
        var room = await StillOpen().AsNoTracking().SingleOrDefaultAsync(r => r.Code == Clean(code), ct);
        return room?.DueAt <= clock.GetUtcNow()
            ? await ChangeAsync<Room?>(code, async (locked, _) =>
            {
                await SaveAsync(locked, ct);
                return locked;
            }, () => null, ct)
            : room;
    }

    /// <summary>
    /// Runs a change while holding the lock on the room's row. Changes to one room take turns, so rules checked
    /// inside still hold when it saves. Two rooms never wait for each other.
    /// </summary>
    public Task<T> ChangeAsync<T>(string code, Func<Room, Play?, Task<T>> change, Func<T> notFound, CancellationToken ct) =>
        db.InTransactionAsync(async () =>
        {
            play = null;
            var now = clock.GetUtcNow();
            var rooms = await db.Rooms
                .FromSql($"select * from rooms where code = {Clean(code)} and closed_at is null and closes_at > {now} for update")
                .ToListAsync(ct);
            if (rooms.SingleOrDefault() is not { } room)
            {
                return notFound();
            }

            play = await LoadAsync(room, ct);

            // After the lock: a request that waited must not use the time from before it waited.
            play?.Settle(clock.GetUtcNow());
            return await change(room, play);
        }, ct);

    public void Begin(Play started) => play = started;

    public async Task SaveAsync(Room room, CancellationToken ct)
    {
        db.ChangeTracker.DetectChanges();
        if (play is not null)
        {
            if (db.ChangeTracker.Entries<Player>().Any(e => e.State != EntityState.Unchanged))
            {
                await db.SaveChangesAsync(ct);
                await RefreshPlayersAsync(room, ct);
                play.PeopleChanged(clock.GetUtcNow());
                room.Version++;
            }

            if (play.WantsNextMovie)
            {
                await DealAsync(room, play, ct);
            }

            Track(play);
            room.DueAt = play.DueAt();
        }

        if (db.ChangeTracker.HasChanges())
        {
            room.Version++;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<RoomView> SaveAndViewAsync(Room room, Sender sender, ClaimsPrincipal user, CancellationToken ct)
    {
        await SaveAsync(room, ct);
        return await ViewAsync(room, sender, user, ct);
    }

    // The room was read before the rest. If something changes in between, the device sees it now and hears about the
    // new version next time. The other order could hide a change until the next one.
    public async Task<RoomView> ViewAsync(Room room, Sender sender, ClaimsPrincipal user, CancellationToken ct)
    {
        var players = await PresentAsync(room, ct);
        play ??= await LoadAsync(room, ct);
        return new(
            room.Code,
            room.Version,
            room.ClosesAt,
            [.. players.Select(p => new PlayerView(p.Id, p.Name, p.Team, p.OnBreak))],
            sender.Player?.Id,
            sender.IsHost,
            sender.IsHost ? await GamesLeftAsync(room.HostId, user, ct) : null,
            play is null ? null : GameView.For(play, sender, await ActorNameAsync(play, ct), await LettersAsync(play, ct), clock.GetUtcNow()),
            await QueueAsync(room, sender, ct),
            room.Language);
    }

    /// <summary>
    /// A player's own team's queue. During a game that is all of it. Between games people can change team, so they see
    /// only what they added themselves.
    /// </summary>
    private async Task<IReadOnlyList<QueuedView>> QueueAsync(Room room, Sender sender, CancellationToken ct)
    {
        if (sender.Player is not { } me)
        {
            return [];
        }

        var all = play is { Game.EndedAt: null };
        return await db.QueuedMovies
            .Where(q => q.RoomId == room.Id && q.Team == me.Team && q.Language == room.Language && (all || q.PlayerId == me.Id))

            // Hidden only once it is decided. A movie that vanished when the other team's queue dealt it would be a hint.
            .Where(q => !db.TurnMovies.Any(t => t.RoomId == room.Id && t.MovieId == q.MovieId && t.Result != null))
            .OrderBy(q => q.Id)
            .Select(q => new QueuedView(q.Id, db.Movies.Single(m => m.Id == q.MovieId).Title, q.PlayerId == me.Id))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Deals a movie that nobody in this room has played: a random one that the rivals queued, or one from the main
    /// list. Returns false when there is none left.
    /// </summary>
    public async Task<bool> DealAsync(Room room, Play dealing, CancellationToken ct)
    {
        var rivals = dealing.Turn!.Team == Team.Red ? Team.Blue : Team.Red;
        var unplayed = db.Movies.Where(m => !db.TurnMovies.Any(t => t.RoomId == room.Id && t.MovieId == m.Id));
        var movie =
            await unplayed.Where(m => db.QueuedMovies.Any(q => q.RoomId == room.Id && q.Team == rivals && q.Language == room.Language && q.MovieId == m.Id))
                .OrderBy(_ => EF.Functions.Random()).FirstOrDefaultAsync(ct) ??
            await unplayed.Where(m => m.Listed && m.Language == room.Language && !db.QueuedMovies.Any(q => q.RoomId == room.Id && q.MovieId == m.Id))
                .OrderBy(_ => EF.Functions.Random()).FirstOrDefaultAsync(ct);
        if (movie is null)
        {
            if (dealing.WantsNextMovie)
            {
                dealing.OutOfMovies(clock.GetUtcNow());
            }

            return false;
        }

        dealing.Deal(movie, clock.GetUtcNow());

        // The guessing team may have queued the same movie. That one stays, and is never dealt.
        await db.QueuedMovies.Where(q => q.RoomId == room.Id && q.Team == rivals && q.MovieId == movie.Id).ExecuteDeleteAsync(ct);
        return true;
    }

    public async Task<Sender> WhoAsync(Room room, Guid? deviceId, ClaimsPrincipal user, CancellationToken ct) => new(
        await db.Players.SingleOrDefaultAsync(p => p.RoomId == room.Id && p.DeviceId == deviceId && p.LeftAt == null, ct),
        await IsHostAsync(room, user, ct));

    public async Task<bool> IsHostAsync(Room room, ClaimsPrincipal user, CancellationToken ct) =>
        user.FindFirstValue("sub") is { } subject && await db.Accounts.AnyAsync(a => a.Id == room.HostId && a.Subject == subject, ct);

    public Task<List<Player>> PresentAsync(Room room, CancellationToken ct) =>
        db.Players.Where(p => p.RoomId == room.Id && p.LeftAt == null).OrderBy(p => p.JoinedAt).ThenBy(p => p.Id).ToListAsync(ct);

    /// <summary>
    /// Worked out from the games themselves, not stored, so the two cannot disagree. A game that ended before its
    /// first turn did is free. Empty means no limit.
    /// </summary>
    public async Task<int?> GamesLeftAsync(Guid hostId, ClaimsPrincipal user, CancellationToken ct)
    {
        if (accounts.IsOwner(user))
        {
            return null;
        }

        var dayAgo = clock.GetUtcNow().AddDays(-1);
        var used = await db.Games.CountAsync(g => g.HostId == hostId && g.StartedAt > dayAgo && (g.Counted || g.EndedAt == null), ct);
        return Math.Max(0, Account.TesterGamesADay - used);
    }

    private async Task<Play?> LoadAsync(Room room, CancellationToken ct)
    {
        if (await db.Games.Where(g => g.RoomId == room.Id).OrderByDescending(g => g.StartedAt).FirstOrDefaultAsync(ct) is not { } game)
        {
            return null;
        }

        var turns = await db.Turns.Where(t => t.GameId == game.Id).OrderBy(t => t.Number).ToListAsync(ct);
        var movies = await db.TurnMovies.Where(m => db.Turns.Any(t => t.Id == m.TurnId && t.GameId == game.Id)).OrderBy(m => m.DealtAt).ThenBy(m => m.Id).ToListAsync(ct);
        return new Play(game, turns, movies, await PresentAsync(room, ct), TimeToObject);
    }

    private async Task RefreshPlayersAsync(Room room, CancellationToken ct) =>
        play = new Play(play!.Game, [.. play.Turns], [.. play.Movies], await PresentAsync(room, ct), TimeToObject);

    /// <summary>Tells the database about turns and movies that the rules added or removed.</summary>
    private void Track(Play changed)
    {
        if (db.Entry(changed.Game).State == EntityState.Detached)
        {
            db.Games.Add(changed.Game);
        }

        db.Turns.AddRange(changed.Turns.Where(t => db.Entry(t).State == EntityState.Detached));
        db.TurnMovies.AddRange(changed.Movies.Where(m => db.Entry(m).State == EntityState.Detached));
        db.Turns.RemoveRange(db.Turns.Local.Where(t => t.GameId == changed.Game.Id).Except(changed.Turns).ToList());
    }

    /// <summary>A movie that someone typed has none, and neither has an English one. GameView decides who gets to see them.</summary>
    private async Task<string?> LettersAsync(Play shown, CancellationToken ct) =>
        shown.Movie?.MovieId is { } id ? await db.Movies.Where(m => m.Id == id && m.Letters != "" && m.Letters != m.Title).Select(m => m.Letters).SingleOrDefaultAsync(ct) : null;

    /// <summary>The last actor may have left the room since.</summary>
    private async Task<string?> ActorNameAsync(Play shown, CancellationToken ct) =>
        shown.LastTurn?.ActorId is { } id ? await db.Players.Where(p => p.Id == id).Select(p => p.Name).SingleOrDefaultAsync(ct) : null;
}
