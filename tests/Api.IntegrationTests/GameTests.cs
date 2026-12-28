using System.Net;
using System.Net.Http.Json;
using Api.Data;
using Api.Games;
using Api.Rooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Api.IntegrationTests;

/// <summary>What PlayTests cannot show: the same rules with a real database, real cookies and taps at the same moment.</summary>
public class GameTests(ApiFixture api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Party(string Code, HttpClient Host, HttpClient Tv, Dictionary<Guid, HttpClient> Phones)
    {
        public Task<RoomView> SeeAsync(HttpClient device) => GetAsync(device, Code);

        public HttpClient Actor(RoomView room) => Phones[room.Game!.Turn!.ActorId!.Value];

        public List<HttpClient> Rivals(RoomView room) =>
            [.. room.Players.Where(p => p.Team != room.Game!.Turn!.Team).Select(p => Phones[p.Id])];

        public Task<HttpResponseMessage> SendAsync(HttpClient device, Move move, TurnView turn, Guid? player = null) =>
            device.PostAsJsonAsync($"/api/rooms/{Code}/game/turns/{turn.Id}", new { move, movieId = turn.MovieId, playerId = player }, AccountTests.Json, Ct);

        public async Task<RoomView> DoAsync(HttpClient device, Move move, TurnView turn, Guid? player = null) =>
            await ReadAsync(await SendAsync(device, move, turn, player));

        public async Task<RoomView> ActAsync()
        {
            var room = await SeeAsync(Tv);
            var actor = Actor(room);
            room = await DoAsync(actor, Move.Show, room.Game!.Turn!);
            return await DoAsync(actor, Move.Start, room.Game!.Turn!);
        }
    }

    private static async Task<RoomView> GetAsync(HttpClient device, string code) =>
        (await device.GetFromJsonAsync<RoomView>($"/api/rooms/{code}", AccountTests.Json, Ct))!;

    private static async Task<RoomView> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RoomView>(AccountTests.Json, Ct))!;
    }

    private async Task<Party> GatherAsync(int players = 4)
    {
        var host = api.SignedInAs($"game-host-{Guid.NewGuid()}");
        await RoomTests.MakeTesterAsync(api, host);
        var code = (await (await host.PostAsync("/api/rooms", null, Ct)).Content.ReadFromJsonAsync<OpenRoom>(Ct))!.Code;
        var phones = new Dictionary<Guid, HttpClient>();
        for (var i = 0; i < players; i++)
        {
            var phone = api.Phone();
            var joined = await ReadAsync(await phone.PutAsJsonAsync($"/api/rooms/{code}/me", new { name = $"P{i}", team = i % 2 == 0 ? "red" : "blue" }, Ct));
            phones[joined.Me!.Value] = phone;
        }

        return new(code, host, api.Phone(), phones);
    }

    private static Task<HttpResponseMessage> StartAsync(Party party, params int[] rounds) =>
        party.Host.PostAsJsonAsync($"/api/rooms/{party.Code}/game", new { rounds, timersOff = false }, Ct);

    /// <summary>Moves the clock of the running turn, instead of waiting two minutes.</summary>
    private async Task LetTimePassAsync(Party party, int seconds)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var room = await db.Rooms.SingleAsync(r => r.Code == party.Code && r.ClosedAt == null, Ct);
        var turn = await db.Turns.SingleAsync(t => t.RunningSince != null && db.Games.Any(g => g.Id == t.GameId && g.RoomId == room.Id), Ct);
        turn.RunningSince = turn.RunningSince!.Value.AddSeconds(-seconds);
        room.DueAt = room.DueAt?.AddSeconds(-seconds);
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_whole_game_from_the_first_turn_to_play_again()
    {
        var party = await GatherAsync();
        var room = await ReadAsync(await StartAsync(party, 1, 2));
        var titles = new HashSet<string>();
        while (!room.Game!.Ended)
        {
            var turn = (await party.ActAsync()).Game!.Turn!;
            Assert.True(titles.Add(turn.Title!)); // No movie twice.
            Assert.Null((await party.SeeAsync(party.Tv)).Game!.Turn!.Title);
            room = await party.DoAsync(party.Rivals(await party.SeeAsync(party.Tv))[0], Move.GotIt, turn);
        }

        Assert.Equal((8, 6, 6), (titles.Count, room.Game.Red, room.Game.Blue)); // 1 in the warm-up and 2 in the first minute, twice.
        Assert.Equal(9, (await party.SeeAsync(party.Host)).GamesLeft);
        Assert.Null(room.GamesLeft);

        var again = await ReadAsync(await StartAsync(party, 1));
        Assert.Equal((Team.Blue, 0, 0), (again.Game!.Turn!.Team, again.Game.Red, again.Game.Blue));
    }

    [Fact]
    public async Task Rivals_who_tap_at_the_same_moment_score_once()
    {
        var party = await GatherAsync(8);
        await StartAsync(party, 1);
        var turn = (await party.ActAsync()).Game!.Turn!;
        var rivals = party.Rivals(await party.SeeAsync(party.Tv));
        await Task.WhenAll(rivals.Concat(rivals).Append(party.Host).Select(r => party.DoAsync(r, Move.GotIt, turn)));
        var after = (await party.SeeAsync(party.Tv)).Game!;
        Assert.Equal((1, 0, 2), (after.Red, after.Blue, after.TurnInRound));
    }

    [Fact]
    public async Task Got_it_and_time_up_at_the_same_moment_give_one_result()
    {
        var party = await GatherAsync();
        await StartAsync(party, 2);
        var turn = (await party.ActAsync()).Game!.Turn!;
        var rivals = party.Rivals(await party.SeeAsync(party.Tv));
        await LetTimePassAsync(party, 121);

        await Task.WhenAll([.. rivals.Select(r => (Task)party.DoAsync(r, Move.GotIt, turn)), .. party.Phones.Values.Select(p => party.SeeAsync(p))]);
        var game = (await party.SeeAsync(party.Tv)).Game!;
        Assert.Equal((Result.TimeUp, Decider.Clock, 0, 2), (game.Last!.Result, game.Last.DecidedBy, game.Red, game.TurnInRound));
        Assert.NotNull(game.Last.Title);
    }

    [Fact]
    public async Task A_screen_that_only_asks_for_news_hears_that_time_is_up()
    {
        var party = await GatherAsync();
        await StartAsync(party, 2);
        await party.ActAsync();
        var version = (await party.SeeAsync(party.Tv)).Version;
        await LetTimePassAsync(party, 121);
        var news = await ReadAsync(await party.Tv.GetAsync($"/api/rooms/{party.Code}?since={version}", Ct));
        Assert.Equal(Result.TimeUp, news.Game!.Last!.Result);
    }

    [Fact]
    public async Task The_title_never_reaches_a_guesser_the_tv_or_a_stranger()
    {
        var party = await GatherAsync();
        await StartAsync(party, 1);
        var title = (await party.ActAsync()).Game!.Turn!.Title!;
        var room = await party.SeeAsync(party.Tv);
        var guesser = party.Phones[room.Players.Single(p => p.Team == Team.Red && p.Id != room.Game!.Turn!.ActorId).Id];
        foreach (var device in new[] { guesser, party.Tv, api.Phone(), party.Host })
        {
            var text = await device.GetStringAsync($"/api/rooms/{party.Code}", Ct);
            Assert.Null((await party.SeeAsync(device)).Game!.Turn!.Title);
            Assert.DoesNotContain(System.Text.Json.JsonSerializer.Serialize(title).Trim('"'), text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.All(await Task.WhenAll(party.Rivals(room).Select(party.SeeAsync)), r => Assert.Equal(title, r.Game!.Turn!.Title));
        Assert.Equal(HttpStatusCode.Forbidden, (await party.SendAsync(guesser, Move.GotIt, room.Game!.Turn!)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await party.SendAsync(party.Tv, Move.GotIt, room.Game!.Turn!)).StatusCode);
    }

    [Fact]
    public async Task During_a_game_nobody_changes_team_not_even_by_leaving_but_newcomers_can_join()
    {
        var party = await GatherAsync();
        await StartAsync(party, 1);
        var (id, phone) = party.Phones.First();
        async Task<HttpStatusCode> JoinAsync(HttpClient device, string team) =>
            (await device.PutAsJsonAsync($"/api/rooms/{party.Code}/me", new { name = "X", team }, Ct)).StatusCode;

        Assert.Equal(HttpStatusCode.Conflict, await JoinAsync(phone, "blue"));
        await phone.DeleteAsync($"/api/rooms/{party.Code}/players/{id}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, await JoinAsync(phone, "blue"));
        Assert.Equal(HttpStatusCode.OK, await JoinAsync(phone, "red"));
        Assert.Equal(HttpStatusCode.OK, await JoinAsync(api.Phone(), "blue"));

        await party.Host.DeleteAsync($"/api/rooms/{party.Code}/game", Ct);
        Assert.Equal(HttpStatusCode.OK, await JoinAsync(phone, "blue"));
    }

    [Fact]
    public async Task A_break_passes_the_turn_on_and_only_the_own_team_or_the_host_can_set_it()
    {
        var party = await GatherAsync();
        await StartAsync(party, 1);
        var room = await party.SeeAsync(party.Tv);
        var actor = room.Game!.Turn!.ActorId!.Value;
        async Task<HttpStatusCode> BreakAsync(HttpClient device, bool onBreak) =>
            (await device.PutAsJsonAsync($"/api/rooms/{party.Code}/players/{actor}/break", new { onBreak }, Ct)).StatusCode;

        Assert.Equal(HttpStatusCode.NotFound, await BreakAsync(party.Rivals(room)[0], true));
        Assert.Equal(HttpStatusCode.NoContent, await BreakAsync(party.Phones[actor], true));
        room = await party.SeeAsync(party.Tv);
        Assert.NotEqual(actor, room.Game!.Turn!.ActorId);
        Assert.True(room.Players.Single(p => p.Id == actor).OnBreak);

        // Taking the turn also ends the break.
        await party.DoAsync(party.Phones[actor], Move.GiveTo, room.Game.Turn, actor);
        room = await party.SeeAsync(party.Tv);
        Assert.Equal((actor, false), (room.Game!.Turn!.ActorId!.Value, room.Players.Single(p => p.Id == actor).OnBreak));
        Assert.Equal(HttpStatusCode.NoContent, await BreakAsync(party.Host, true));
        Assert.Equal(HttpStatusCode.NoContent, await BreakAsync(party.Phones[actor], false));
    }

    [Fact]
    public async Task Undo_after_the_next_actor_saw_a_movie_works_in_the_database_too()
    {
        var party = await GatherAsync();
        await StartAsync(party, 1);
        var turn = (await party.ActAsync()).Game!.Turn!;
        var room = await party.DoAsync(party.Rivals(await party.SeeAsync(party.Tv))[0], Move.GotIt, turn);
        await party.DoAsync(party.Actor(room), Move.Show, room.Game!.Turn!);

        room = await party.DoAsync(party.Host, Move.Undo, turn);
        Assert.Equal((turn.Id, Stage.Paused, 0, 1), (room.Game!.Turn!.Id, room.Game.Turn.Stage, room.Game.Red, room.Game.TurnInRound));
        await party.DoAsync(party.Host, Move.Resume, room.Game.Turn);
        room = await party.DoAsync(party.Host, Move.GotIt, room.Game.Turn);
        Assert.Equal((1, Decider.Host, 2), (room.Game!.Red, room.Game.Last!.DecidedBy, room.Game.TurnInRound));
    }

    [Fact]
    public async Task Only_the_host_starts_a_game_and_both_teams_need_a_player()
    {
        var party = await GatherAsync(1);
        Assert.Equal(HttpStatusCode.Conflict, (await StartAsync(party, 1)).StatusCode);
        var full = await GatherAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await StartAsync(full with { Host = api.SignedInAs("stranger") }, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await StartAsync(full, 9)).StatusCode);

        var started = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => StartAsync(full, 1)));
        var games = await Task.WhenAll(started.Select(ReadAsync));
        Assert.Single(games.Select(g => g.Game!.Id).Distinct());

        var settings = await full.Host.PutAsJsonAsync($"/api/rooms/{full.Code}/game", new { timersOff = true, turnsPerTeam = 1 }, Ct);
        Assert.Equal((true, 1), ((await ReadAsync(settings)).Game!.TimersOff, (await full.SeeAsync(full.Tv)).Game!.TurnsPerTeam));
    }

    [Fact]
    public async Task Two_rooms_of_one_host_cannot_both_use_the_last_game()
    {
        var one = await GatherAsync();
        var code = (await (await one.Host.PostAsync("/api/rooms", null, Ct)).Content.ReadFromJsonAsync<OpenRoom>(Ct))!.Code;
        foreach (var team in new[] { "red", "blue" })
        {
            await api.Phone().PutAsJsonAsync($"/api/rooms/{code}/me", new { name = "X", team }, Ct);
        }

        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var host = await db.Rooms.Where(r => r.Code == code && r.ClosedAt == null).Select(r => r.HostId).SingleAsync(Ct);
            var now = DateTimeOffset.UtcNow;
            db.Games.AddRange(Enumerable.Range(0, 9).Select(_ => new Game { Id = Guid.NewGuid(), HostId = host, StartedAt = now, EndedAt = now, Counted = true }));
            db.Games.Add(new Game { Id = Guid.NewGuid(), HostId = host, StartedAt = now, EndedAt = now }); // Ended before a turn: free.
            await db.SaveChangesAsync(Ct);
        }

        Assert.Equal(1, (await one.SeeAsync(one.Host)).GamesLeft);
        var results = await Task.WhenAll(StartAsync(one, 1), StartAsync(one with { Code = code }, 1));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Select(r => r.StatusCode).Order());
    }

    [Fact]
    public async Task When_the_site_is_full_new_games_wait_and_running_ones_go_on()
    {
        var running = await GatherAsync();
        await StartAsync(running, 1);
        await using var app = api.StartAnotherCopy(("Games:MaxAtOnce", "1"));
        var party = await GatherAsync();
        var host = api.Phone(app);
        host.DefaultRequestHeaders.Authorization = party.Host.DefaultRequestHeaders.Authorization;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await StartAsync(party with { Host = host }, 1)).StatusCode);
        Assert.Equal(Stage.Acting, (await running.ActAsync()).Game!.Turn!.Stage);
    }

    [Fact]
    public async Task Deleting_a_room_keeps_its_games_without_names()
    {
        var party = await GatherAsync();
        var game = (await ReadAsync(await StartAsync(party, 1))).Game!;
        var turn = (await party.ActAsync()).Game!.Turn!;
        await party.DoAsync(party.Host, Move.GotIt, turn);
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Rooms.Where(r => db.Games.Any(g => g.Id == game.Id && g.RoomId == r.Id)).ExecuteDeleteAsync(Ct);

        Assert.Null((await db.Games.SingleAsync(g => g.Id == game.Id, Ct)).RoomId);
        Assert.All(await db.Turns.Where(t => t.GameId == game.Id).ToListAsync(Ct), t => Assert.Null(t.ActorId));
        Assert.Equal(Result.Guessed, (await db.TurnMovies.SingleAsync(m => m.TurnId == turn.Id, Ct)).Result);
    }
}
