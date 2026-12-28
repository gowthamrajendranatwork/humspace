using Azure.Monitor.OpenTelemetry.AspNetCore;

namespace Api.Platform;

public static class Telemetry
{
    /// <summary>Sends logs, metrics and traces to Application Insights when a connection string is set.</summary>
    public static void AddTelemetry(this WebApplicationBuilder builder)
    {
        if (string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
        {
            return;
        }

        builder.Services.AddOpenTelemetry()
            .UseAzureMonitor()
            .WithTracing(t => t.AddSource("Npgsql"));
    }
}
