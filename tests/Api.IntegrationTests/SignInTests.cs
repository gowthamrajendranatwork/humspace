using System.Net;
using System.Net.Http.Json;
using System.Web;
using Api.Accounts;
using Api.Platform;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Api.IntegrationTests;

public class SignInTests(ApiFixture api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpClient Browser(WebApplicationFactory<Program> app) =>
        app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    /// <summary>Follows the redirects a browser would, and returns the response that sets the session cookie.</summary>
    private static async Task<HttpResponseMessage> SignInAsync(HttpClient browser, string user, string returnUrl = "/", string callback = "/auth/callback")
    {
        var start = await browser.GetAsync($"/auth/login?returnUrl={Uri.EscapeDataString(returnUrl)}", Ct);
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        Assert.StartsWith(FakeEntra.Authority + "/authorize", start.Headers.Location!.ToString(), StringComparison.Ordinal);
        var query = HttpUtility.ParseQueryString(start.Headers.Location.Query);
        Assert.Equal("https://localhost" + callback, query["redirect_uri"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        return await browser.GetAsync($"{callback}?code={Uri.EscapeDataString($"{user}|{query["nonce"]}")}&state={Uri.EscapeDataString(query["state"]!)}", Ct);
    }

    [Fact]
    public async Task Signing_in_opens_the_users_own_notes_and_signing_out_closes_them()
    {
        var browser = Browser(api.Factory);
        Assert.Equal(new Session(false, null), await browser.GetFromJsonAsync<Session>("/auth/session", Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/notes", Ct)).StatusCode);

        var done = await SignInAsync(browser, "cookie-user", "/notes/1");
        Assert.Equal("/notes/1", done.Headers.Location!.ToString());

        Assert.Equal(new Session(true, "Name of cookie-user"), await browser.GetFromJsonAsync<Session>("/auth/session", Ct));
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/notes", Ct)).StatusCode);

        browser.DefaultRequestHeaders.Add("X-Requested-With", "web");
        Assert.Equal(HttpStatusCode.OK, (await browser.PostAsync("/auth/logout", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/notes", Ct)).StatusCode);
    }

    [Fact]
    public async Task The_same_person_gets_the_same_notes_with_a_cookie_and_with_a_token()
    {
        await api.SignedInAs("both-ways").PostAsJsonAsync("/api/notes", new { title = "Shared", body = "x" }, Ct);
        var browser = Browser(api.Factory);
        await SignInAsync(browser, "both-ways");
        Assert.Contains("Shared", await browser.GetStringAsync("/api/notes", Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_session_cookie_is_hidden_from_scripts_and_other_sites()
    {
        var done = await SignInAsync(Browser(api.Factory), "cookie-flags");
        var cookie = done.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("__Host-session=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_change_that_another_site_could_send_is_refused()
    {
        var browser = Browser(api.Factory);
        await SignInAsync(browser, "forgery");
        Assert.Equal(HttpStatusCode.Forbidden, (await browser.PostAsJsonAsync("/api/notes", new { title = "x", body = "x" }, Ct)).StatusCode);

        browser.DefaultRequestHeaders.Add("X-Requested-With", "web");
        Assert.Equal(HttpStatusCode.Created, (await browser.PostAsJsonAsync("/api/notes", new { title = "x", body = "x" }, Ct)).StatusCode);
    }

    [Fact]
    public async Task Another_copy_of_the_api_accepts_the_same_cookie()
    {
        var done = await SignInAsync(Browser(api.Factory), "two-copies");
        var cookie = done.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("__Host-session=", StringComparison.Ordinal)).Split(';')[0];

        await using var otherCopy = api.StartAnotherCopy();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/notes");
        request.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.OK, (await Browser(otherCopy).SendAsync(request, Ct)).StatusCode);
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("/\t/evil.example")]
    [InlineData("")]
    public async Task Signing_in_never_leads_to_another_site(string returnUrl) =>
        Assert.Equal("/", (await SignInAsync(Browser(api.Factory), "open-redirect", returnUrl)).Headers.Location!.ToString());

    [Theory]
    [InlineData("owner", true)]
    [InlineData("someone-else", false)]
    [InlineData("unverified-owner", false)]
    public async Task With_google_set_up_hosts_use_it_and_only_the_owners_confirmed_email_is_owner(string user, bool isOwner)
    {
        await using var app = api.StartAnotherCopy(
            ("Authentication:Schemes:Google:Authority", FakeEntra.Authority),
            ("Authentication:Schemes:Google:ClientId", FakeEntra.ClientId),
            ("Authentication:Schemes:Google:ClientSecret", FakeEntra.GoogleSecret),
            ("Owner:Emails", "owner@test.example,unverified-owner@test.example"));
        var browser = Browser(app);
        await SignInAsync(browser, user, callback: "/auth/google");
        Assert.Equal(new AccountView("Name of " + user, isOwner, isOwner), await browser.GetFromJsonAsync<AccountView>("/api/account", Ct));
    }

    [Fact]
    public async Task A_cancelled_sign_in_returns_to_the_sign_in_page()
    {
        var browser = Browser(api.Factory);
        var start = await browser.GetAsync("/auth/login", Ct);
        var state = HttpUtility.ParseQueryString(start.Headers.Location!.Query)["state"];
        var back = await browser.GetAsync($"/auth/callback?error=access_denied&state={Uri.EscapeDataString(state!)}", Ct);
        Assert.Equal("/sign-in?failed", back.Headers.Location!.ToString());
    }
}
