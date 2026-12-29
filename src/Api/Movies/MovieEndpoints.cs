using System.ComponentModel.DataAnnotations;
using Api.Data;
using Api.Platform;
using Api.Rooms;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Api.Movies;

public record ListedMovie(Guid Id, string Title, string Letters, int Year);

/// <summary>Either a movie from the main list, or a title as someone typed it.</summary>
public record QueueMovie(Guid? MovieId, [property: StringLength(Movie.MaxTitle)] string? Title);

public static class MovieEndpoints
{
    public static void MapMovies(this WebApplication app)
    {
        // The whole list, because it is small: the phone searches it at every letter without asking again.
        app.MapGet("/api/movies", async (string? language, AppDbContext db, CancellationToken ct) =>
        {
            // Text, because a language in the address would only match with its capital letter. A page from before the languages names none: Tamil.
            Enum.TryParse(language, ignoreCase: true, out Language chosen);
            return await db.Movies.Where(m => m.Listed && m.Language == chosen).OrderBy(m => m.Letters).Select(m => new ListedMovie(m.Id, m.Title, m.Letters, m.Year)).ToListAsync(ct);
        }).AllowAnonymous();

        app.MapPost("/api/rooms/{code}/queue", AddAsync).AllowAnonymous();
        app.MapDelete("/api/rooms/{code}/queue/{id:guid}", RemoveAsync).AllowAnonymous();
    }

    /// <summary>Adding the same movie twice, for example after a lost reply, adds it once.</summary>
    private static Task<Results<Ok<RoomView>, NotFound, Conflict, ValidationProblem>> AddAsync(
        string code, QueueMovie input, HttpContext http, AppDbContext db, RoomState rooms, Device device, TimeProvider clock, CancellationToken ct) =>
        rooms.ChangeAsync(code, async Task<Results<Ok<RoomView>, NotFound, Conflict, ValidationProblem>> (room, _) =>
        {
            var sender = await rooms.WhoAsync(room, device.Find(http), http.User, ct);
            if (sender.Player is not { } me)
            {
                return TypedResults.NotFound();
            }

            var title = input.Title?.Trim() ?? "";
            if (input.MovieId is null && title.Length == 0)
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["title"] = ["Choose a movie or type a title."] });
            }

            var mine = await db.QueuedMovies.Where(q => q.RoomId == room.Id && q.PlayerId == me.Id).Select(q => q.MovieId).ToListAsync(ct);
            var movie = await FindAsync(input.MovieId, title, room.Language, db, ct);
            if (movie is null || !mine.Contains(movie.Id))
            {
                if ((movie is null && input.MovieId is not null) ||
                    mine.Count >= QueuedMovie.MaxForOnePlayer ||
                    (movie is not null && await IsTakenAsync(movie.Id, room, me, db, ct)))
                {
                    return TypedResults.Conflict();
                }

                if (movie is null or { Listed: false })
                {
                    movie = await CountTypedAsync(movie?.Title ?? title, room.Language, db, clock, ct);
                }

                db.QueuedMovies.Add(new QueuedMovie
                {
                    Id = Guid.CreateVersion7(clock.GetUtcNow()),
                    RoomId = room.Id,
                    Team = me.Team,
                    Language = room.Language,
                    PlayerId = me.Id,
                    MovieId = movie.Id,
                });
            }

            return TypedResults.Ok(await rooms.SaveAndViewAsync(room, sender, http.User, ct));
        }, () => TypedResults.NotFound(), ct);

    /// <summary>A player can remove what they can see: their own, and during a game the whole team's.</summary>
    private static Task<Results<Ok<RoomView>, NotFound>> RemoveAsync(
        string code, Guid id, HttpContext http, AppDbContext db, RoomState rooms, Device device, CancellationToken ct) =>
        rooms.ChangeAsync(code, async Task<Results<Ok<RoomView>, NotFound>> (room, play) =>
        {
            var sender = await rooms.WhoAsync(room, device.Find(http), http.User, ct);
            if (sender.Player is not { } me)
            {
                return TypedResults.NotFound();
            }

            var playing = play is { Game.EndedAt: null };
            if (await db.QueuedMovies.SingleOrDefaultAsync(q => q.Id == id && q.RoomId == room.Id && q.Team == me.Team && (playing || q.PlayerId == me.Id), ct) is { } queued)
            {
                db.QueuedMovies.Remove(queued);
            }

            return TypedResults.Ok(await rooms.SaveAndViewAsync(room, sender, http.User, ct));
        }, () => TypedResults.NotFound(), ct);

    /// <summary>Someone who types the exact name of a listed movie means that movie, so it cannot come twice.</summary>
    private static async Task<Movie?> FindAsync(Guid? id, string title, Language language, AppDbContext db, CancellationToken ct)
    {
        if (id is not null)
        {
            return await db.Movies.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id && m.Listed && m.Language == language, ct);
        }

#pragma warning disable CA1304, CA1311, CA1862 // This runs in the database, which has one culture.
        return await db.Movies.AsNoTracking()
            .Where(m => m.Language == language || !m.Listed)
            .Where(m => m.Title.ToLower() == title.ToLower() || m.Letters.ToLower() == title.ToLower())
            .OrderByDescending(m => m.Listed).ThenByDescending(m => m.Year)
            .FirstOrDefaultAsync(ct);
#pragma warning restore CA1304, CA1311, CA1862
    }

    /// <summary>
    /// Already played, or already in this team's queue. The movie being acted does not count as played: a refusal would
    /// tell a guesser that they typed the right one.
    /// </summary>
    private static async Task<bool> IsTakenAsync(Guid movieId, Room room, Player me, AppDbContext db, CancellationToken ct) =>
        await db.TurnMovies.AnyAsync(t => t.RoomId == room.Id && t.MovieId == movieId && t.Result != null, ct) ||
        await db.QueuedMovies.AnyAsync(q => q.RoomId == room.Id && q.Team == me.Team && q.MovieId == movieId, ct);

    /// <summary>One row for each title, also when two rooms type it at the same moment.</summary>
    private static async Task<Movie> CountTypedAsync(string title, Language language, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        (await db.Movies.FromSql($"""
            insert into movies (id, title, letters, year, listed, times_typed, language)
            values ({Guid.CreateVersion7(clock.GetUtcNow())}, {title}, '', 0, false, 1, {language.ToString()})
            on conflict (title, year) do update set times_typed = movies.times_typed + 1
            returning *
            """).AsNoTracking().ToListAsync(ct)).Single();
}
