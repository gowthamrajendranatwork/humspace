using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Api.Accounts;

namespace Api.IntegrationTests;

public class AccountTests(ApiFixture api)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<NewCode> CreateCodeAsync(int maxUses = 1)
    {
        var response = await api.Owner().PostAsJsonAsync("/api/owner/codes", new { label = "Family", maxUses, daysValid = 7 }, Ct);
        return (await response.Content.ReadFromJsonAsync<NewCode>(Ct))!;
    }

    private static async Task<HttpStatusCode> UseAsync(HttpClient client, string code) =>
        (await client.PostAsJsonAsync("/api/account/code", new { code }, Ct)).StatusCode;

    private static async Task<bool> CanHostAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<AccountView>("/api/account", Ct))!.CanHost;

    [Fact]
    public async Task A_new_account_cannot_host_until_it_uses_a_code()
    {
        var host = api.SignedInAs("new-host");
        Assert.Equal(new AccountView("Name of new-host", false, false), await host.GetFromJsonAsync<AccountView>("/api/account", Ct));
        Assert.Equal(HttpStatusCode.Forbidden, (await host.PostAsync("/api/rooms", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await UseAsync(host, "WRONG-CODE"));

        var code = await CreateCodeAsync();
        Assert.Equal(HttpStatusCode.OK, await UseAsync(host, code.Code.Replace("-", " ", StringComparison.Ordinal).ToLowerInvariant()));
        Assert.True(await CanHostAsync(host));
        Assert.Equal(HttpStatusCode.OK, await UseAsync(host, code.Code)); // Sent again after a lost reply.
    }

    [Fact]
    public async Task A_code_never_works_more_often_than_allowed_even_at_the_same_moment()
    {
        var code = await CreateCodeAsync(maxUses: 2);
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => UseAsync(api.SignedInAs($"rush-{i}"), code.Code)));
        Assert.Equal(2, results.Count(r => r == HttpStatusCode.OK));

        var codes = await api.Owner().GetFromJsonAsync<CodeView[]>("/api/owner/codes", Ct);
        Assert.Equal(2, codes!.Single(c => c.Id == code.Details.Id).Uses);
    }

    [Fact]
    public async Task A_code_the_owner_ended_stops_working()
    {
        var code = await CreateCodeAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await api.Owner().DeleteAsync($"/api/owner/codes/{code.Details.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await UseAsync(api.SignedInAs("too-late"), code.Code));
        Assert.Equal(HttpStatusCode.NotFound, (await api.Owner().DeleteAsync($"/api/owner/codes/{Guid.NewGuid()}", Ct)).StatusCode);
    }

    [Fact]
    public async Task The_owner_can_make_someone_a_tester_and_switch_them_off()
    {
        var host = api.SignedInAs("flagged");
        Assert.False(await CanHostAsync(host));
        var row = (await api.Owner().GetFromJsonAsync<HostView[]>("/api/owner/hosts", Json, Ct))!.Single(h => h.Email == "flagged@test.example");

        await api.Owner().PutAsJsonAsync($"/api/owner/hosts/{row.Id}", new { kind = "tester", disabled = false }, Ct);
        Assert.True(await CanHostAsync(host));
        await api.Owner().PutAsJsonAsync($"/api/owner/hosts/{row.Id}", new { kind = "tester", disabled = true }, Ct);
        Assert.False(await CanHostAsync(host));

        // A new code must not undo it.
        await UseAsync(host, (await CreateCodeAsync()).Code);
        Assert.False(await CanHostAsync(host));
        Assert.Equal(HttpStatusCode.NotFound, (await api.Owner().PutAsJsonAsync($"/api/owner/hosts/{Guid.NewGuid()}", new { kind = "guest" }, Ct)).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/owner/hosts")]
    [InlineData("GET", "/api/owner/codes")]
    [InlineData("DELETE", "/api/owner/codes/01234567-0123-0123-0123-012345678901")]
    public async Task Only_the_owner_reaches_the_owners_page(string method, string path)
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await api.SignedInAs("curious").SendAsync(new HttpRequestMessage(new HttpMethod(method), path), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Phone().SendAsync(new HttpRequestMessage(new HttpMethod(method), path), Ct)).StatusCode);
    }

    [Fact]
    public async Task Trying_many_codes_is_stopped()
    {
        await using var app = api.StartAnotherCopy(("RateLimit:WrongCodes", "2"));
        var client = api.Phone(app);
        client.DefaultRequestHeaders.Authorization = api.SignedInAs("guesser").DefaultRequestHeaders.Authorization;
        Assert.Equal(HttpStatusCode.NotFound, await UseAsync(client, "AAAA"));
        Assert.Equal(HttpStatusCode.NotFound, await UseAsync(client, "BBBB"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await UseAsync(client, (await CreateCodeAsync()).Code));
    }
}
