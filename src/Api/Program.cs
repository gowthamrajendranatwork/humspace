using System.Text.Json;
using System.Text.Json.Serialization;
using Api.Accounts;
using Api.Analysis;
using Api.Data;
using Api.Games;
using Api.Movies;
using Api.Notes;
using Api.Platform;
using Api.Rooms;

var migrateOnly = args.Contains("migrate");

// "migrate" is a command, not a setting, so keep it out of configuration.
var builder = WebApplication.CreateBuilder(args.Where(a => a != "migrate").ToArray());

builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = 1024 * 1024;
});

// JSON logs everywhere except a developer's own terminal.
if (!builder.Environment.IsDevelopment())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole();
}

builder.AddTelemetry();
builder.AddDatabase();

if (migrateOnly)
{
    // Runs as a one-off job, with its own database identity, before a new version takes traffic.
    builder.Services.AddScoped<Migrator>();
    await using var job = builder.Build();
    await using var scope = job.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<Migrator>().RunAsync(CancellationToken.None);
    return;
}

builder.AddSecurity();
builder.AddWeb();
builder.AddAnalysisClient();
builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));
builder.Services.AddScoped<CurrentAccount>();
builder.Services.AddScoped<RoomState>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSecurity();

app.MapPlatformEndpoints();
app.MapSignIn();
app.MapAccounts();
app.MapRooms();
app.MapGames();
app.MapMovies();
app.MapNotes();
app.MapWeb();

app.Run();

/// <summary>Public so the integration tests can start the real application.</summary>
public partial class Program;
