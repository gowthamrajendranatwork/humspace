using Microsoft.EntityFrameworkCore;

namespace Api.Data;

public static class Transactions
{
    /// <summary>
    /// Runs all of the work or none of it. After a lost connection it starts again from the beginning, so the work
    /// must read what it needs inside.
    /// </summary>
    public static Task<T> InTransactionAsync<T>(this AppDbContext db, Func<Task<T>> work, CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var result = await work();
            await transaction.CommitAsync(ct);
            return result;
        });
}
