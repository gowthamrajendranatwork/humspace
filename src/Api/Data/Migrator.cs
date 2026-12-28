using Api.Movies;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Api.Data;

/// <summary>
/// Applies schema changes, then gives the API's role the least it needs: read and write rows, never change the schema.
/// </summary>
public partial class Migrator(AppDbContext db, NpgsqlDataSource source, IConfiguration configuration, ILogger<Migrator> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await db.Database.MigrateAsync(cancellationToken);
        await MainList.LoadAsync(db, cancellationToken);
        LogMigrated(logger);

        var role = configuration["Database:AppRole"];
        if (string.IsNullOrEmpty(role))
        {
            return;
        }

        await EnsureRoleAsync(role, configuration["Database:AppRoleObjectId"], cancellationToken);
        await GrantAsync(role, cancellationToken);
        LogGranted(logger, role);
    }

    private async Task EnsureRoleAsync(string role, string? objectId, CancellationToken cancellationToken)
    {
        await using var exists = source.CreateCommand("select exists (select from pg_roles where rolname = $1)");
        exists.Parameters.AddWithValue(role);
        if ((bool)(await exists.ExecuteScalarAsync(cancellationToken))!)
        {
            return;
        }

        if (string.IsNullOrEmpty(objectId))
        {
            throw new InvalidOperationException($"Database role '{role}' does not exist and Database:AppRoleObjectId is not set.");
        }

        // Azure keeps this function in the "postgres" database. It links the role to the API's managed identity.
        await using var admin = Database.CreateSource(configuration, "postgres");
        await using var create = admin.CreateCommand(
            "select * from pg_catalog.pgaadauth_create_principal_with_oid($1, $2, 'service', false, false)");
        create.Parameters.AddWithValue(role);
        create.Parameters.AddWithValue(objectId);
        await create.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task GrantAsync(string role, CancellationToken cancellationToken)
    {
        var quoted = new NpgsqlCommandBuilder().QuoteIdentifier(role);
#pragma warning disable CA2100 // The role name cannot be a parameter here, so it is quoted as an identifier above.
        await using var grant = source.CreateCommand($"""
            grant usage on schema public to {quoted};
            grant select, insert, update, delete on all tables in schema public to {quoted};
            grant usage, select on all sequences in schema public to {quoted};
            alter default privileges in schema public grant select, insert, update, delete on tables to {quoted};
            alter default privileges in schema public grant usage, select on sequences to {quoted};
            revoke insert, update, delete on "__EFMigrationsHistory" from {quoted};
            """);
#pragma warning restore CA2100
        await grant.ExecuteNonQueryAsync(cancellationToken);
    }

    [LoggerMessage(LogLevel.Information, "Database schema is up to date")]
    private static partial void LogMigrated(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Granted row access to {Role}")]
    private static partial void LogGranted(ILogger logger, string role);
}
