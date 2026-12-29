using System.Net;
using System.Net.Http.Json;
using Api.Data;
using Api.Games;
using Api.Movies;
using Api.Rooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Api.IntegrationTests;

/// <summary>The movies that each team keeps for the other: who sees them, and when they are dealt.</summary>
public class QueueTests(ApiFixture api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Party(string Code, HttpClient Host, HttpClient Red, HttpClient Red2, HttpClient Blue, HttpClient Blue2)
    {
        public HttpClient[] Phones => [Red, Red2, Blue, Blue2];
    }

    private static async Task<RoomView> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RoomView>(AccountTests.Json, Ct))!;
    }

    private static async Task<RoomView> SeeAsync(Party party, HttpClient device) => await ReadAsync(await device.GetAsync($"/api/rooms/{party.Code}", Ct));

    private static Task<HttpResponseMessage> JoinAsync(string code, HttpClient phone, string team) =>
        phone.PutAsJsonAsync($"/api/rooms/{code}/me", new { name = "X", team }, Ct);

    private static Task<HttpResponseMessage> TypeAsync(Party party, HttpClient phone, string title) =>
        phone.PostAsJsonAsync($"/api/rooms/{party.Code}/queue", new { title }, Ct);

    private static Task<HttpResponseMessage> PickAsync(Party party, HttpClient phone, Guid movieId) =>
        phone.PostAsJsonAsync($"/api/rooms/{party.Code}/queue", new { movieId }, Ct);

    private static async Task<List<ListedMovie>> ListAsync(HttpClient phone) => (await phone.GetFromJsonAsync<List<ListedMovie>>("/api/movies", Ct))!;

    private static async Task<RoomView> StartAsync(Party party, params int[] rounds) =>
        await ReadAsync(await party.Host.PostAsJsonAsync($"/api/rooms/{party.Code}/game", new { rounds, timersOff = false }, Ct));

    private static async Task<RoomView> DoAsync(Party party, HttpClient phone, Move move, TurnView turn) =>
        await ReadAsync(await phone.PostAsJsonAsync($"/api/rooms/{party.Code}/game/turns/{turn.Id}", new { move, movieId = turn.MovieId }, AccountTests.Json, Ct));

    private static async Task<HttpClient> ActorAsync(Party party)
    {
        foreach (var phone in party.Phones)
        {
            if (await SeeAsync(party, phone) is { Game.Turn: { } turn } room && turn.ActorId == room.Me)
            {
                return phone;
            }
        }

        throw new InvalidOperationException("Nobody acts.");
    }

    private async Task<Party> GatherAsync()
    {
        var host = api.SignedInAs($"queue-host-{Guid.NewGuid()}");
        await RoomTests.MakeTesterAsync(api, host);
        var code = (await (await host.PostAsync("/api/rooms", null, Ct)).Content.ReadFromJsonAsync<OpenRoom>(Ct))!.Code;
        var party = new Party(code, host, api.Phone(), api.Phone(), api.Phone(), api.Phone());
        foreach (var (phone, team) in party.Phones.Zip(["red", "red", "blue", "blue"]))
        {
            await JoinAsync(code, phone, team);
        }

        return party;
    }

    [Fact]
    public async Task A_team_acts_what_the_other_team_queued_and_the_list_after_that()
    {
        var party = await GatherAsync();
        var typed = $"Our own film {Guid.NewGuid()}";
        await ReadAsync(await TypeAsync(party, party.Blue, $"  {typed} "));
        await ReadAsync(await TypeAsync(party, party.Red, "Red wrote this"));

        var turn = (await StartAsync(party, 1)).Game!.Turn!;
        var actor = await ActorAsync(party);
        turn = (await DoAsync(party, actor, Move.Show, turn)).Game!.Turn!;
        Assert.Equal((typed, null), (turn.Title, turn.Letters));
        Assert.Empty((await SeeAsync(party, party.Blue)).Queue);

        turn = (await DoAsync(party, actor, Move.Swap, turn)).Game!.Turn!;
        Assert.Contains(await ListAsync(actor), m => m.Title == turn.Title && m.Letters == turn.Letters);
        Assert.Equal(["Red wrote this"], (await SeeAsync(party, party.Red)).Queue.Select(q => q.Title));
    }

    [Fact]
    public async Task Before_a_game_you_see_only_your_own_and_during_it_your_whole_team()
    {
        var party = await GatherAsync();
        await TypeAsync(party, party.Red, "One");
        await TypeAsync(party, party.Red2, "Two");
        Assert.Equal([("One", true)], (await SeeAsync(party, party.Red)).Queue.Select(q => (q.Title, q.Mine)));
        var other = (await SeeAsync(party, party.Red2)).Queue.Single();
        await party.Red.DeleteAsync($"/api/rooms/{party.Code}/queue/{other.Id}", Ct);

        await StartAsync(party, 1);
        Assert.Equal([("One", true), ("Two", false)], (await SeeAsync(party, party.Red)).Queue.Select(q => (q.Title, q.Mine)));
        foreach (var device in new[] { party.Blue, party.Host, api.Phone() })
        {
            Assert.Empty((await SeeAsync(party, device)).Queue);
        }

        await party.Blue.DeleteAsync($"/api/rooms/{party.Code}/queue/{other.Id}", Ct);
        var left = await ReadAsync(await party.Red.DeleteAsync($"/api/rooms/{party.Code}/queue/{other.Id}", Ct));
        Assert.Equal(["One"], left.Queue.Select(q => q.Title));
    }

    [Fact]
    public async Task The_same_movie_is_queued_once_however_it_is_written()
    {
        var party = await GatherAsync();
        var movie = (await ListAsync(party.Red)).First(m => m.Letters == "Enthiran");
        await ReadAsync(await PickAsync(party, party.Red, movie.Id));
        await ReadAsync(await PickAsync(party, party.Red, movie.Id)); // The answer was lost, so the phone sends it again.
        var room = await ReadAsync(await TypeAsync(party, party.Red, "enthiran"));
        Assert.Equal([movie.Title], room.Queue.Select(q => q.Title));
        Assert.Equal(HttpStatusCode.Conflict, (await PickAsync(party, party.Red2, movie.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PickAsync(party, party.Blue, movie.Id)).StatusCode); // The other team may have the same idea.
    }

    [Fact]
    public async Task A_guesser_learns_nothing_from_their_own_queue()
    {
        var party = await GatherAsync();
        var movie = (await ListAsync(party.Red))[0];
        await PickAsync(party, party.Red, movie.Id);
        await PickAsync(party, party.Blue, movie.Id);
        var turn = (await StartAsync(party, 1)).Game!.Turn!;
        var actor = await ActorAsync(party);
        turn = (await DoAsync(party, actor, Move.Show, turn)).Game!.Turn!;
        Assert.Equal(movie.Title, turn.Title);

        // Still in the list, and typing it is not refused.
        var guesser = actor == party.Red ? party.Red2 : party.Red;
        Assert.Equal([movie.Title], (await SeeAsync(party, guesser)).Queue.Select(q => q.Title));
        await party.Red.DeleteAsync($"/api/rooms/{party.Code}/queue/{(await SeeAsync(party, party.Red)).Queue[0].Id}", Ct);
        Assert.Equal(HttpStatusCode.OK, (await PickAsync(party, guesser, movie.Id)).StatusCode);

        await DoAsync(party, actor, Move.Start, turn);
        await DoAsync(party, party.Blue, Move.GotIt, turn);
        Assert.Empty((await SeeAsync(party, guesser)).Queue);
        Assert.Equal(HttpStatusCode.Conflict, (await PickAsync(party, party.Blue, movie.Id)).StatusCode); // Played tonight.
    }

    [Fact]
    public async Task What_you_queued_moves_with_you_to_the_other_team()
    {
        var party = await GatherAsync();
        await TypeAsync(party, party.Red, "Both");
        await TypeAsync(party, party.Red, "Mine");
        await TypeAsync(party, party.Blue, "Both");
        await JoinAsync(party.Code, party.Red, "blue");
        await StartAsync(party, 1);
        Assert.Equal(["Both", "Mine"], (await SeeAsync(party, party.Blue)).Queue.Select(q => q.Title).Order());
        Assert.Empty((await SeeAsync(party, party.Red2)).Queue);
    }

    [Fact]
    public async Task Only_players_queue_and_nobody_fills_the_table()
    {
        var party = await GatherAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await TypeAsync(party, party.Host, "X")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await party.Host.DeleteAsync($"/api/rooms/{party.Code}/queue/{Guid.NewGuid()}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await TypeAsync(party, party.Red, " ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await TypeAsync(party, party.Red, new string('x', Movie.MaxTitle + 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PickAsync(party, party.Red, Guid.NewGuid())).StatusCode);

        for (var i = 0; i < QueuedMovie.MaxForOnePlayer; i++)
        {
            await ReadAsync(await TypeAsync(party, party.Red, $"Film {i}"));
        }

        Assert.Equal(HttpStatusCode.Conflict, (await TypeAsync(party, party.Red, "One more")).StatusCode);
    }

    [Fact]
    public async Task Typed_titles_are_counted_once_for_each_room_and_never_join_the_list()
    {
        var title = $"Typed {Guid.NewGuid()}";
        foreach (var party in await Task.WhenAll(GatherAsync(), GatherAsync()))
        {
            await ReadAsync(await TypeAsync(party, party.Red, title));
            await ReadAsync(await TypeAsync(party, party.Red, title));
        }

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var movie = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Movies.SingleAsync(m => m.Title == title, Ct);
        Assert.Equal((false, 2), (movie.Listed, movie.TimesTyped));
        Assert.DoesNotContain(await ListAsync(api.Phone()), m => m.Title == title);
    }

    [Fact]
    public async Task Rapid_fire_deals_the_next_movie_with_the_answer()
    {
        var party = await GatherAsync();
        await TypeAsync(party, party.Blue, "First");
        await TypeAsync(party, party.Blue, "Second");
        var turn = (await StartAsync(party, 3)).Game!.Turn!;
        var actor = await ActorAsync(party);
        turn = (await DoAsync(party, actor, Move.Show, turn)).Game!.Turn!;
        await DoAsync(party, actor, Move.Start, turn);

        // Four taps for one movie: one point, one new movie.
        var taps = await Task.WhenAll(new[] { party.Blue, party.Blue2, party.Host, party.Blue }.Select(p => DoAsync(party, p, Move.GotIt, turn)));
        Assert.All(taps, t => Assert.Equal((1, turn.Id), (t.Game!.Red, t.Game.Turn!.Id)));
        var next = (await SeeAsync(party, actor)).Game!.Turn!;
        Assert.Equal(["First", "Second"], new[] { turn.Title, next.Title }.Order());

        var passed = (await DoAsync(party, actor, Move.Skip, next)).Game!.Turn!;
        Assert.Equal((1, 1, Stage.Acting), (passed.PassesLeft, passed.Guessed, passed.Stage));
        Assert.NotNull(passed.Title);
    }

    private static Task<HttpResponseMessage> ChooseAsync(Party party, HttpClient device, string language) =>
        device.PutAsJsonAsync($"/api/rooms/{party.Code}/language", new { language }, Ct);

    [Fact]
    public async Task One_language_is_played_at_a_time_and_the_other_queue_waits()
    {
        var party = await GatherAsync();
        await TypeAsync(party, party.Blue, "Tamil idea");
        Assert.Equal(HttpStatusCode.Unauthorized, (await ChooseAsync(party, party.Red, "english")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ChooseAsync(party, party.Host, "klingon")).StatusCode);
        Assert.Equal(Language.English, (await ReadAsync(await ChooseAsync(party, party.Host, "english"))).Language);
        Assert.Empty((await SeeAsync(party, party.Blue)).Queue);

        var english = (await party.Blue.GetFromJsonAsync<List<ListedMovie>>("/api/movies?language=english", Ct))!;
        var tamil = await ListAsync(party.Blue);
        Assert.Empty(english.Select(m => m.Id).Intersect(tamil.Select(m => m.Id)));
        Assert.Equal(HttpStatusCode.Conflict, (await PickAsync(party, party.Blue, tamil[0].Id)).StatusCode);
        await ReadAsync(await PickAsync(party, party.Blue, english[0].Id));

        var turn = (await StartAsync(party, 1)).Game!.Turn!;
        Assert.Equal(HttpStatusCode.Conflict, (await ChooseAsync(party, party.Host, "tamil")).StatusCode);
        var actor = await ActorAsync(party);
        turn = (await DoAsync(party, actor, Move.Show, turn)).Game!.Turn!;
        Assert.Equal((english[0].Title, null), (turn.Title, turn.Letters));
        turn = (await DoAsync(party, actor, Move.Swap, turn)).Game!.Turn!;
        Assert.Contains(english, m => m.Title == turn.Title);

        await party.Host.DeleteAsync($"/api/rooms/{party.Code}/game", Ct);
        await ChooseAsync(party, party.Host, "tamil");
        Assert.Equal(["Tamil idea"], (await SeeAsync(party, party.Blue)).Queue.Select(q => q.Title));
    }
}
