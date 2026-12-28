using Api.Accounts;

namespace Api.UnitTests;

public class TesterCodeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_code_is_found_however_people_type_it()
    {
        var (code, text) = TesterCode.Create("Family", 1, Now, TimeSpan.FromDays(1));
        Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}$", text);
        Assert.Equal(code.Hash, TesterCode.HashOf(" " + text.ToLowerInvariant().Replace('-', ' ')));
    }

    [Fact]
    public void A_code_ends_when_it_is_used_up_or_expires()
    {
        var (code, _) = TesterCode.Create("Family", 1, Now, TimeSpan.FromDays(1));
        Assert.True(code.CanBeUsed(Now));
        Assert.False(code.CanBeUsed(Now.AddDays(1)));
        code.Uses = 1;
        Assert.False(code.CanBeUsed(Now));
    }
}
