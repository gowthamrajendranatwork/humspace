using System.Net;

namespace Api.IntegrationTests;

public class WebTests(ApiFixture api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/")]
    [InlineData("/notes/123")]
    public async Task Every_screen_address_returns_the_page_with_files_from_its_own_version(string path)
    {
        var response = await api.Anonymous().GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"src=\"{ApiFixture.AssetOrigin}/assets/app.js\"", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Contains($"script-src 'self' {ApiFixture.AssetOrigin};", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    [Fact]
    public async Task Assets_can_be_kept_forever_and_loaded_from_another_address()
    {
        var response = await api.Anonymous().GetAsync("/assets/app.js", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TimeSpan.FromDays(365), response.Headers.CacheControl!.MaxAge);
        Assert.Equal("*", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Theory]
    [InlineData("/assets/missing.js", HttpStatusCode.NotFound)]
    [InlineData("/auth/missing", HttpStatusCode.NotFound)]
    [InlineData("/api/missing", HttpStatusCode.Unauthorized)]
    public async Task Missing_files_and_endpoints_do_not_return_the_page(string path, HttpStatusCode expected) =>
        Assert.Equal(expected, (await api.Anonymous().GetAsync(path, Ct)).StatusCode);
}
