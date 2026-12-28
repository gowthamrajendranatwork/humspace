using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace Api.Platform;

public static class Endpoints
{
    public static void MapPlatformEndpoints(this WebApplication app)
    {
        // Live: is the process running? It must not check the database, or an outage there would restart every copy.
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();

        // Ready: can this copy serve requests?
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();

        // The release pipeline uses this to prove which version is answering.
        app.MapGet("/version", (IConfiguration c) => new { version = c["APP_VERSION"] ?? "dev" }).AllowAnonymous();
    }
}
