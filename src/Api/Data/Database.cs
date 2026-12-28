using Azure.Core;
using Azure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Api.Data;

public static class Database
{
    private static readonly TokenRequestContext PostgresToken = new(["https://ossrdbms-aad.database.windows.net/.default"]);

    public static void AddDatabase(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton(_ => CreateSource(builder.Configuration));

        builder.Services.AddDbContext<AppDbContext>((services, o) =>
            o.UseNpgsql(services.GetRequiredService<NpgsqlDataSource>(), pg => pg.EnableRetryOnFailure()));
    }

    /// <summary>Opens the app's database, or another one on the same server.</summary>
    public static NpgsqlDataSource CreateSource(IConfiguration configuration, string? database = null)
    {
        var source = new NpgsqlDataSourceBuilder(configuration.GetConnectionString("Db")
            ?? throw new InvalidOperationException("Set ConnectionStrings__Db. See .env.example."));
        source.ConnectionStringBuilder.GssEncryptionMode = GssEncryptionMode.Disable; // TLS is used instead.
        source.ConnectionStringBuilder.Database = database ?? source.ConnectionStringBuilder.Database;

        if (configuration.GetValue<bool>("Database:UseEntraId"))
        {
            // In Azure there is no database password. The app's managed identity gets a short-lived token instead.
            var credential = new DefaultAzureCredential();
            source.UsePeriodicPasswordProvider(
                async (_, ct) => (await credential.GetTokenAsync(PostgresToken, ct)).Token,
                successRefreshInterval: TimeSpan.FromMinutes(30),
                failureRefreshInterval: TimeSpan.FromSeconds(5));
        }

        return source.Build();
    }
}

public class DatabaseHealthCheck(NpgsqlDataSource source) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var command = source.CreateCommand("select 1");
        await command.ExecuteScalarAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
