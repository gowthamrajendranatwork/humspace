using System.Net;
using System.Net.Http.Headers;
using Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Api.IntegrationTests;

public class PlatformTests(ApiFixture api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    [InlineData("/version")]
    public async Task Platform_endpoints_need_no_sign_in(string path) =>
        Assert.Equal(HttpStatusCode.OK, (await api.Anonymous().GetAsync(path, Ct)).StatusCode);

    [Fact]
    public async Task Notes_are_closed_without_a_token() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().GetAsync("/api/notes", Ct)).StatusCode);

    [Fact]
    public async Task A_token_for_another_app_is_refused()
    {
        var client = api.Anonymous();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiFixture.TokenFor("alice", "another-app"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/notes", Ct)).StatusCode);
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var headers = (await api.Anonymous().GetAsync("/version", Ct)).Headers;
        Assert.Equal("nosniff", headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("max-age", headers.GetValues("Strict-Transport-Security").Single(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("create table sneaky (id int)")]
    [InlineData("drop table notes")]
    [InlineData("delete from \"__EFMigrationsHistory\"")]
    public async Task The_api_database_role_cannot_change_the_schema(string sql)
    {
        await using var source = NpgsqlDataSource.Create(api.ApiConnectionString);
#pragma warning disable CA2100
        await using var command = source.CreateCommand(sql);
#pragma warning restore CA2100
        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task Every_model_change_has_a_migration()
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        Assert.False(scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.HasPendingModelChanges());
    }
}
