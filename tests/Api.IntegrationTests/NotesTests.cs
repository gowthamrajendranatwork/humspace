using System.Net;
using System.Net.Http.Json;
using Api.Analysis;
using Api.Notes;

namespace Api.IntegrationTests;

public class NotesTests(ApiFixture api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<NoteView> CreateAsync(HttpClient client, string title = "Title")
    {
        var response = await client.PostAsJsonAsync("/api/notes", new { title, body = "Hello there world." }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<NoteView>(Ct))!;
    }

    [Fact]
    public async Task A_note_can_be_created_read_listed_and_deleted()
    {
        var client = api.SignedInAs("crud-user");
        var note = await CreateAsync(client);

        Assert.Equal(note, await client.GetFromJsonAsync<NoteView>($"/api/notes/{note.Id}", Ct));
        Assert.Equal([note], (await client.GetFromJsonAsync<NoteView[]>("/api/notes", Ct))!);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/notes/{note.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/notes/{note.Id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task One_user_cannot_see_or_delete_another_users_note()
    {
        var alice = api.SignedInAs("alice");
        var mallory = api.SignedInAs("mallory");
        var note = await CreateAsync(alice, "Private");

        Assert.Equal(HttpStatusCode.NotFound, (await mallory.GetAsync($"/api/notes/{note.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await mallory.GetAsync($"/api/notes/{note.Id}/analysis", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await mallory.DeleteAsync($"/api/notes/{note.Id}", Ct)).StatusCode);
        Assert.Empty((await mallory.GetFromJsonAsync<NoteView[]>("/api/notes", Ct))!);
        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync($"/api/notes/{note.Id}", Ct)).StatusCode);
    }

    [Theory]
    [InlineData("""{"title":"","body":"x"}""")]
    [InlineData("""{"body":"x"}""")]
    [InlineData("""not json""")]
    public async Task Bad_input_is_refused(string json)
    {
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await api.SignedInAs("bad-input").PostAsync("/api/notes", content, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Analysis_comes_from_the_python_service()
    {
        var client = api.SignedInAs("analyst");
        var note = await CreateAsync(client);
        var analysis = await client.GetFromJsonAsync<TextAnalysis>($"/api/notes/{note.Id}/analysis", Ct);
        Assert.Equal(3, analysis!.Words);
        Assert.Equal(["hello"], analysis.TopTerms);
    }
}
