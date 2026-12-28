using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Api.Analysis;
using Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Api.Notes;

public record CreateNote(
    [property: Required, StringLength(Note.MaxTitle, MinimumLength = 1)] string Title,
    [property: Required, StringLength(Note.MaxBody)] string Body);

public record NoteView(Guid Id, string Title, string Body, DateTimeOffset CreatedAt)
{
    public static NoteView From(Note n) => new(n.Id, n.Title, n.Body, n.CreatedAt);
}

public static class NoteEndpoints
{
    public static void MapNotes(this WebApplication app)
    {
        var notes = app.MapGroup("/api/notes");

        notes.MapPost("/", async Task<Created<NoteView>> (CreateNote input, ClaimsPrincipal user, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var note = Note.Create(OwnerOf(user), input.Title, input.Body, clock.GetUtcNow());
            db.Notes.Add(note);
            await db.SaveChangesAsync(ct);
            return TypedResults.Created($"/api/notes/{note.Id}", NoteView.From(note));
        });

        notes.MapGet("/", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            (await Mine(db, user).OrderByDescending(n => n.CreatedAt).Take(100).ToListAsync(ct)).Select(NoteView.From));

        notes.MapGet("/{id:guid}", async Task<Results<Ok<NoteView>, NotFound>> (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            await Mine(db, user).SingleOrDefaultAsync(n => n.Id == id, ct) is { } note
                ? TypedResults.Ok(NoteView.From(note))
                : TypedResults.NotFound());

        notes.MapDelete("/{id:guid}", async Task<Results<NoContent, NotFound>> (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            await Mine(db, user).Where(n => n.Id == id).ExecuteDeleteAsync(ct) == 1
                ? TypedResults.NoContent()
                : TypedResults.NotFound());

        notes.MapGet("/{id:guid}/analysis", async Task<Results<Ok<TextAnalysis>, NotFound>> (Guid id, ClaimsPrincipal user, AppDbContext db, AnalysisClient analysis, CancellationToken ct) =>
            await Mine(db, user).SingleOrDefaultAsync(n => n.Id == id, ct) is { } note
                ? TypedResults.Ok(await analysis.AnalyzeAsync(note.Body, ct))
                : TypedResults.NotFound());
    }

    // Every query starts here, so one user can never reach another user's rows.
    private static IQueryable<Note> Mine(AppDbContext db, ClaimsPrincipal user)
    {
        var owner = OwnerOf(user);
        return db.Notes.Where(n => n.OwnerId == owner);
    }

    private static string OwnerOf(ClaimsPrincipal user) =>
        user.FindFirstValue("sub") ?? throw new InvalidOperationException("The access policy guarantees a sub claim.");
}
