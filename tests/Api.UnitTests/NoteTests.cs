using Api.Notes;

namespace Api.UnitTests;

public class NoteTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(-5));

    [Fact]
    public void Create_trims_text_and_stores_time_in_utc()
    {
        var note = Note.Create("user-1", "  Title ", " Body  ", Now);

        Assert.Equal("Title", note.Title);
        Assert.Equal("Body", note.Body);
        Assert.Equal(TimeSpan.Zero, note.CreatedAt.Offset);
        Assert.Equal(Now, note.CreatedAt);
    }

    [Theory]
    [InlineData("", "Title")]
    [InlineData("user-1", "   ")]
    public void Create_refuses_a_missing_owner_or_title(string owner, string title) =>
        Assert.Throws<ArgumentException>(() => Note.Create(owner, title, "Body", Now));

    [Fact]
    public void Create_drops_time_the_database_cannot_store() =>
        Assert.Equal(Now, Note.Create("u", "a", "", Now.AddTicks(7)).CreatedAt);

    [Fact]
    public void Create_gives_every_note_its_own_id() =>
        Assert.NotEqual(Note.Create("u", "a", "", Now).Id, Note.Create("u", "a", "", Now).Id);
}
