using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using Api.Analysis;
using Api.Data;
using Api.IntegrationTests;
using Azure.Core;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(ApiFixture))]

namespace Api.IntegrationTests;

/// <summary>
/// Starts the real API against a real PostgreSQL. The API connects with its restricted role, as it does in Azure.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string AssetOrigin = "https://version-1.test";
    private const string Issuer = "https://tests.example";
    private const string Audience = "api";
    private static readonly byte[] SigningKey = RandomNumberGenerator.GetBytes(32);

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private readonly string webRoot = Directory.CreateTempSubdirectory("web").FullName;
    private WebApplicationFactory<Program>? factory;

    public string ApiConnectionString { get; private set; } = "";

    public WebApplicationFactory<Program> Factory => factory!;

    public async ValueTask InitializeAsync()
    {
        // A tiny stand-in for the built React app. The real one is tested in a browser.
        Directory.CreateDirectory(Path.Combine(webRoot, "assets"));
        await File.WriteAllTextAsync(Path.Combine(webRoot, "index.html"), """<script type="module" src="./assets/app.js"></script>""");
        await File.WriteAllTextAsync(Path.Combine(webRoot, "assets", "app.js"), "export {}");

        await postgres.StartAsync();

        // Stands in for the function Azure provides, which links a role to a managed identity.
        await postgres.ExecScriptAsync("""
            create database app;
            set allow_system_table_mods = on;
            create function pg_catalog.pgaadauth_create_principal_with_oid(role text, object_id text, type text, admin boolean, mfa boolean)
            returns text language plpgsql as $$
            begin
              if object_id <> 'api-object-id' or type <> 'service' or admin then raise exception 'wrong arguments'; end if;
              execute format('create role %I login password %L', role, role);
              return 'Created role for ' || role;
            end $$;
            """);

        var ownerConnectionString = new NpgsqlConnectionStringBuilder(postgres.GetConnectionString()) { Database = "app" }.ConnectionString;
        await using (var migrator = Start(ownerConnectionString))
        await using (var scope = migrator.Services.CreateAsyncScope())
        {
            var job = ActivatorUtilities.CreateInstance<Migrator>(scope.ServiceProvider);
            await job.RunAsync(CancellationToken.None);
            await job.RunAsync(CancellationToken.None); // Running it again must be harmless.
        }

        ApiConnectionString = new NpgsqlConnectionStringBuilder(ownerConnectionString)
        {
            Username = "app_api",
            Password = "app_api",
        }.ConnectionString;
        factory = Start(ApiConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        if (factory is not null)
        {
            await factory.DisposeAsync();
        }

        await postgres.DisposeAsync();
        Directory.Delete(webRoot, recursive: true);
    }

    public WebApplicationFactory<Program> StartAnotherCopy() => Start(ApiConnectionString);

    public HttpClient Anonymous() => Factory.CreateClient();

    public HttpClient SignedInAs(string user)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenFor(user, Audience));
        return client;
    }

    public static string TokenFor(string user, string audience) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Issuer,
        Audience = audience,
        Subject = new ClaimsIdentity([new Claim("sub", user)]),
        Expires = DateTime.UtcNow.AddMinutes(5),
        SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(SigningKey), SecurityAlgorithms.HmacSha256),
    });

    private WebApplicationFactory<Program> Start(string connectionString) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseSetting("environment", "Production");
            web.UseSetting("ConnectionStrings:Db", connectionString);
            web.UseSetting("Database:AppRole", "app_api");
            web.UseSetting("Database:AppRoleObjectId", "api-object-id");
            web.UseSetting("Analysis:BaseUrl", "http://analysis.test");
            web.UseSetting("Analysis:DevToken", "service-token");
            web.UseSetting("Authentication:Schemes:Bearer:ValidIssuer", Issuer);
            web.UseSetting("Authentication:Schemes:Bearer:ValidAudiences:0", Audience);
            web.UseSetting("Authentication:Schemes:Bearer:SigningKeys:0:Issuer", Issuer);
            web.UseSetting("Authentication:Schemes:Bearer:SigningKeys:0:Value", Convert.ToBase64String(SigningKey));
            web.UseSetting("Authentication:Schemes:OpenIdConnect:Authority", FakeEntra.Authority);
            web.UseSetting("Authentication:Schemes:OpenIdConnect:ClientId", FakeEntra.ClientId);
            web.UseSetting("Web:AssetOrigin", AssetOrigin);
            web.UseWebRoot(webRoot);
            web.ConfigureTestServices(services =>
            {
                services.AddHttpClient<AnalysisClient>().ConfigurePrimaryHttpMessageHandler(() => new FakeAnalysis());
                services.AddSingleton<TokenCredential>(new FakeIdentity());
                services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, o => o.BackchannelHttpHandler = new FakeEntra());
            });
        });

    /// <summary>Stands in for the Python service, using its published contract.</summary>
    private sealed class FakeAnalysis : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(request.Headers.Authorization?.Parameter == "service-token" && request.RequestUri?.AbsolutePath == "/analyze"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { words = 3, sentences = 1, top_terms = new[] { "hello" } }) }
                : new HttpResponseMessage(HttpStatusCode.Unauthorized));
    }
}
