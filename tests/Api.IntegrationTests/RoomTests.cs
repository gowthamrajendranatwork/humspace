using System.Net;
using System.Net.Http.Json;
using Api.Data;
using Api.Rooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Api.IntegrationTests;

public class RoomTests(ApiFixture api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A host of their own for each test, because one host may have only a few rooms open.</summary>
    private async Task<(HttpClient Host, string Code)> OpenAsync()
    {
        var host = api.SignedInAs($"host-{Guid.NewGuid()}");
        await MakeTesterAsync(api, host);
        var response = await host.PostAsync("/api/rooms", null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (host, (await response.Content.ReadFromJsonAsync<OpenRoom>(Ct))!.Code);
    }

    internal static async Task MakeTesterAsync(ApiFixture api, HttpClient host)
    {
        var made = await api.Owner().PostAsJsonAsync("/api/owner/codes", new { label = "Test", maxUses = 1, daysValid = 1 }, Ct);
        var code = (await made.Content.ReadFromJsonAsync<Accounts.NewCode>(Ct))!.Code;
        Assert.Equal(HttpStatusCode.OK, (await host.PostAsJsonAsync("/api/account/code", new { code }, Ct)).StatusCode);
    }

    private static async Task<RoomView> JoinAsync(HttpClient phone, string code, string name, string team)
    {
        var response = await phone.PutAsJsonAsync($"/api/rooms/{code}/me", new { name, team }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RoomView>(AccountTests.Json, Ct))!;
    }

    private static async Task<RoomView> ViewAsync(HttpClient device, string code) =>
        (await device.GetFromJsonAsync<RoomView>($"/api/rooms/{code}", AccountTests.Json, Ct))!;

    [Fact]
    public async Task Players_join_two_teams_without_signing_in_and_every_screen_sees_them()
    {
        var (host, code) = await OpenAsync();
        var (asha, tv) = (api.Phone(), api.Phone());
        await JoinAsync(asha, code, "  Asha ", "red");
        await JoinAsync(host, code, "Ravi", "blue");

        var seen = await ViewAsync(tv, code.ToLowerInvariant());
        Assert.Equal([("Asha", Team.Red), ("Ravi", Team.Blue)], seen.Players.Select(p => (p.Name, p.Team)));
        Assert.Null(seen.Me);
        Assert.False(seen.IsHost);
        Assert.Equal(seen.Players[0].Id, (await ViewAsync(asha, code)).Me);
        Assert.True((await ViewAsync(host, code)).IsHost);
    }

    [Fact]
    public async Task Scanning_the_other_code_moves_a_player_instead_of_adding_one()
    {
        var (_, code) = await OpenAsync();
        var phone = api.Phone();
        var first = await JoinAsync(phone, code, "Asha", "red");
        var moved = await JoinAsync(phone, code, "Asha", "blue");
        Assert.Equal((first.Me, Team.Blue), (moved.Players.Single().Id, moved.Players.Single().Team));

        var again = await JoinAsync(phone, code, "Asha", "blue"); // A retry.
        Assert.Equal(moved.Version, again.Version);
    }

    [Fact]
    public async Task Two_taps_at_the_same_moment_add_one_player()
    {
        var (_, code) = await OpenAsync();
        var phone = api.Phone();
        await ViewAsync(phone, code); // The phone gets its cookie when the page opens.
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => JoinAsync(phone, code, "Asha", "red")));
        Assert.Single((await ViewAsync(phone, code)).Players);
    }

    [Fact]
    public async Task A_device_that_is_up_to_date_gets_an_empty_answer()
    {
        var (_, code) = await OpenAsync();
        var tv = api.Phone();
        var version = (await ViewAsync(tv, code)).Version;
        Assert.Equal(HttpStatusCode.NoContent, (await tv.GetAsync($"/api/rooms/{code}?since={version}", Ct)).StatusCode);
        await JoinAsync(api.Phone(), code, "Asha", "red");
        Assert.Equal(HttpStatusCode.OK, (await tv.GetAsync($"/api/rooms/{code}?since={version}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Only_the_host_or_the_player_can_remove_a_player()
    {
        var (host, code) = await OpenAsync();
        var (asha, ravi) = (api.Phone(), api.Phone());
        var ashaId = (await JoinAsync(asha, code, "Asha", "red")).Me;
        var raviId = (await JoinAsync(ravi, code, "Ravi", "red")).Me;

        Assert.Equal(HttpStatusCode.NotFound, (await ravi.DeleteAsync($"/api/rooms/{code}/players/{ashaId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ravi.DeleteAsync($"/api/rooms/{code}/players/{raviId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await host.DeleteAsync($"/api/rooms/{code}/players/{ashaId}", Ct)).StatusCode);
        Assert.Empty((await ViewAsync(asha, code)).Players);
        Assert.Equal(ashaId, (await JoinAsync(asha, code, "Asha", "blue")).Me); // Back as the same player.
    }

    [Fact]
    public async Task Only_the_host_can_close_a_room_and_then_it_is_gone()
    {
        var (host, code) = await OpenAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignedInAs("stranger").DeleteAsync($"/api/rooms/{code}", Ct)).StatusCode);
        Assert.Contains((await host.GetFromJsonAsync<OpenRoom[]>("/api/rooms", Ct))!, r => r.Code == code);

        Assert.Equal(HttpStatusCode.NoContent, (await host.DeleteAsync($"/api/rooms/{code}", Ct)).StatusCode);
        Assert.Empty((await host.GetFromJsonAsync<OpenRoom[]>("/api/rooms", Ct))!);
        Assert.Equal(HttpStatusCode.NotFound, (await api.Phone().GetAsync($"/api/rooms/{code}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.Phone().PutAsJsonAsync($"/api/rooms/{code}/me", new { name = "Asha", team = "red" }, Ct)).StatusCode);
    }

    [Fact]
    public async Task A_host_can_have_only_a_few_rooms_open_even_when_asking_all_at_once()
    {
        var (host, _) = await OpenAsync();
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => host.PostAsync("/api/rooms", null, Ct)));
        Assert.Equal(Room.MaxOpenForOneHost - 1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(3, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task A_full_room_takes_nobody_else_but_its_players_can_still_move()
    {
        var (_, code) = await OpenAsync();
        var phones = Enumerable.Range(0, Room.MaxPlayers).Select(_ => api.Phone()).ToList();
        await Task.WhenAll(phones.Select(p => JoinAsync(p, code, "Guest", "red")));
        Assert.Equal(HttpStatusCode.Conflict, (await api.Phone().PutAsJsonAsync($"/api/rooms/{code}/me", new { name = "Late", team = "red" }, Ct)).StatusCode);
        await JoinAsync(phones[0], code, "Guest", "blue");
    }

    [Fact]
    public async Task Rooms_end_after_twelve_hours_and_names_are_deleted_a_week_later()
    {
        var (host, code) = await OpenAsync();
        await JoinAsync(api.Phone(), code, "Asha", "red");
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = await db.Rooms.Where(r => r.Code == code && r.ClosedAt == null).Select(r => r.Id).SingleAsync(Ct);

        await db.Rooms.Where(r => r.Id == id).ExecuteUpdateAsync(r => r.SetProperty(x => x.ClosesAt, DateTimeOffset.UtcNow.AddMinutes(-1)), Ct);
        Assert.Equal(HttpStatusCode.NotFound, (await api.Phone().GetAsync($"/api/rooms/{code}", Ct)).StatusCode);

        await db.Rooms.Where(r => r.Id == id).ExecuteUpdateAsync(r => r.SetProperty(x => x.ClosesAt, DateTimeOffset.UtcNow.AddDays(-8)), Ct);
        await host.PostAsync("/api/rooms", null, Ct);
        Assert.False(await db.Players.AnyAsync(p => p.RoomId == id, Ct));
    }

    [Theory]
    [InlineData("""{"name":"  ","team":"red"}""")]
    [InlineData("""{"name":"A name that is far too long","team":"red"}""")]
    [InlineData("""{"name":"Asha","team":"green"}""")]
    [InlineData("""{"name":"Asha"}""")]
    public async Task Bad_input_is_refused(string json)
    {
        var (_, code) = await OpenAsync();
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await api.Phone().PutAsync($"/api/rooms/{code}/me", content, Ct)).StatusCode);
    }

    [Fact]
    public async Task Another_site_cannot_act_for_a_player()
    {
        var (_, code) = await OpenAsync();
        var phone = api.Phone();
        phone.DefaultRequestHeaders.Remove("X-Requested-With");
        Assert.Equal(HttpStatusCode.Forbidden, (await phone.PutAsJsonAsync($"/api/rooms/{code}/me", new { name = "Asha", team = "red" }, Ct)).StatusCode);
    }

    [Fact]
    public async Task Phones_that_share_an_address_do_not_share_a_limit()
    {
        var (_, code) = await OpenAsync();
        await using var app = api.StartAnotherCopy(("RateLimit:PerMinute", "5"));
        var phones = Enumerable.Range(0, 4).Select(_ => api.Phone(app)).ToList();
        foreach (var phone in phones)
        {
            for (var i = 0; i < 4; i++)
            {
                Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync($"/api/rooms/{code}", Ct)).StatusCode);
            }
        }

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            statuses.Add((await phones[0].GetAsync($"/api/rooms/{code}", Ct)).StatusCode);
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }

    [Fact]
    public async Task Trying_many_room_codes_is_stopped_but_players_in_the_room_do_not_notice()
    {
        var (_, code) = await OpenAsync();
        await using var app = api.StartAnotherCopy(("RateLimit:WrongCodes", "2"));
        var (player, stranger) = (api.Phone(app), api.Phone(app));
        await JoinAsync(player, code, "Asha", "red");
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync("/api/rooms/AAAA", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync("/api/rooms/EEEE", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await stranger.GetAsync($"/api/rooms/{code}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await player.GetAsync($"/api/rooms/{code}", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_made_up_device_cookie_is_ignored()
    {
        var (_, code) = await OpenAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/rooms/{code}");
        request.Headers.Add("Cookie", $"__Host-device={Guid.NewGuid()}");
        var response = await api.Phone().SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-device=", StringComparison.Ordinal));
    }
}
