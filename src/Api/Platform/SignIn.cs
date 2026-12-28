using System.Security.Claims;
using Api.Data;
using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Api.Platform;

public record Session(bool SignedIn, string? Name);

/// <summary>
/// People sign in at Microsoft Entra, and the API then gives the browser a cookie. Scripts on the page never see a token.
/// Programs, such as the end-to-end tests, send an Entra token instead.
/// </summary>
public static class SignIn
{
    private const string Cookie = CookieAuthenticationDefaults.AuthenticationScheme;
    private const string Entra = OpenIdConnectDefaults.AuthenticationScheme;
    private const string BearerOrCookie = "BearerOrCookie";
    private const string EntraSettings = "Authentication:Schemes:OpenIdConnect";

    public static void AddSignIn(this WebApplicationBuilder builder)
    {
        var development = builder.Environment.IsDevelopment();
        var devSignIn = IsDevSignIn(builder.Configuration, builder.Environment);

        // Every copy of the API must read the same cookies, before and after a release, so the keys live in the database.
        builder.Services.AddDataProtection().SetApplicationName("api").PersistKeysToDbContext<AppDbContext>();

        var authentication = builder.Services.AddAuthentication(BearerOrCookie)
            .AddPolicyScheme(BearerOrCookie, null, o => o.ForwardDefaultSelector = http =>
                http.Request.Headers.Authorization.Count > 0 ? "Bearer" : Cookie)
            // Issuer, audience and keys come from configuration: Authentication:Schemes:Bearer.
            .AddJwtBearer(o => o.MapInboundClaims = false)
            .AddCookie(Cookie, o =>
            {
                // Browsers accept a __Host- cookie only over HTTPS and only from this exact address.
                o.Cookie.Name = development ? "session" : "__Host-session";
                o.Cookie.SecurePolicy = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Lax;
                // A fixed end, so someone removed from Entra loses access within a working day.
                o.ExpireTimeSpan = TimeSpan.FromHours(8);
                o.SlidingExpiration = false;
                // The page decides where to send people, so answer with a status instead of a redirect.
                o.Events.OnRedirectToLogin = c => Answer(c.Response, StatusCodes.Status401Unauthorized);
                o.Events.OnRedirectToAccessDenied = c => Answer(c.Response, StatusCodes.Status403Forbidden);
            });

        if (devSignIn)
        {
            return;
        }

        var settings = builder.Configuration.GetSection(EntraSettings);
        if (string.IsNullOrEmpty(settings["ClientId"]))
        {
            throw new InvalidOperationException($"Set {EntraSettings}:ClientId, or in development Authentication:DevSignIn.");
        }

        authentication.AddOpenIdConnect(Entra, o =>
        {
            o.Authority = settings["Authority"];
            o.ClientId = settings["ClientId"];
            o.ClientSecret = settings["ClientSecret"]; // Normally empty. See ProveIdentity.
            o.SignInScheme = Cookie;
            o.CallbackPath = "/auth/callback";
            o.ResponseType = OpenIdConnectResponseType.Code;
            o.ResponseMode = OpenIdConnectResponseMode.Query;
            o.CorrelationCookie.SameSite = SameSiteMode.Lax;
            o.NonceCookie.SameSite = SameSiteMode.Lax;
            o.MapInboundClaims = false;
            o.Prompt = "select_account"; // On a shared computer, the next person can pick their own account.
            o.Events.OnTokenValidated = KeepOnlyWhatWeUse;
            o.Events.OnRemoteFailure = c =>
            {
                c.Response.Redirect("/sign-in?failed");
                c.HandleResponse();
                return Task.CompletedTask;
            };
            if (string.IsNullOrEmpty(o.ClientSecret))
            {
                o.Events.OnAuthorizationCodeReceived = ProveIdentity;
            }
        });

        builder.Services.AddSingleton<TokenCredential>(_ => new DefaultAzureCredential());
    }

    public static void MapSignIn(this WebApplication app)
    {
        var auth = app.MapGroup("/auth").AllowAnonymous();

        // Always 200, because being signed out is a normal answer.
        auth.MapGet("/session", (ClaimsPrincipal user) =>
            new Session(user.Identity?.IsAuthenticated == true, user.FindFirstValue("name")));

        if (IsDevSignIn(app.Configuration, app.Environment))
        {
            auth.MapGet("/login", (string? returnUrl, string? user) => TypedResults.SignIn(
                PrincipalFor(user ?? "dev", user ?? "Dev User"), Returning(returnUrl), Cookie));
        }
        else
        {
            auth.MapGet("/login", (string? returnUrl) => TypedResults.Challenge(Returning(returnUrl), [Entra]));
        }

        auth.MapPost("/logout", SignOutHttpResult () => TypedResults.SignOut(null, [Cookie]));
        auth.MapFallback("{**path}", () => TypedResults.NotFound());
    }

    /// <summary>
    /// Another site can make a browser send our cookie, but it cannot add a header. So changes need one.
    /// </summary>
    public static void UseForgeryProtection(this WebApplication app) => app.Use((http, next) =>
    {
        var readOnly = HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method) || HttpMethods.IsOptions(http.Request.Method);
        if (!readOnly && http.User.Identity?.AuthenticationType == Cookie && !http.Request.Headers.ContainsKey("X-Requested-With"))
        {
            return Answer(http.Response, StatusCodes.Status403Forbidden);
        }

        return next(http);
    });

    /// <summary>Signs anyone in without a password. It can only exist on a developer's computer.</summary>
    private static bool IsDevSignIn(IConfiguration configuration, IHostEnvironment environment) =>
        environment.IsDevelopment() && configuration.GetValue<bool>("Authentication:DevSignIn");

    // Only paths on this site, or a link could send someone who just signed in to a copy of it.
    private static AuthenticationProperties Returning(string? url) => new()
    {
        RedirectUri = url is ['/', ..] and not ['/', '/' or '\\', ..] && !url.Any(char.IsControl) ? url : "/",
    };

    private static ClaimsPrincipal PrincipalFor(string id, string? name) =>
        new(new ClaimsIdentity([new Claim("sub", id), new Claim("name", name ?? "")], Cookie, "name", "roles"));

    // Entra sends more claims than we need. Every request carries the cookie, so keep it small.
    private static Task KeepOnlyWhatWeUse(Microsoft.AspNetCore.Authentication.OpenIdConnect.TokenValidatedContext context)
    {
        var user = context.Principal!;
        var id = user.FindFirstValue("sub") ?? throw new InvalidOperationException("The identity token has no sub claim.");
        context.Principal = PrincipalFor(id, user.FindFirstValue("name") ?? user.FindFirstValue("preferred_username"));
        return Task.CompletedTask;
    }

    // Entra must know that this server is really our app. Instead of a stored password, show a token
    // that only this app's managed identity can get. scripts/provision.sh sets up the trust.
    private static async Task ProveIdentity(AuthorizationCodeReceivedContext context)
    {
        var credential = context.HttpContext.RequestServices.GetRequiredService<TokenCredential>();
        var proof = await credential.GetTokenAsync(new TokenRequestContext(["api://AzureADTokenExchange/.default"]), context.HttpContext.RequestAborted);
        context.TokenEndpointRequest!.ClientAssertionType = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer";
        context.TokenEndpointRequest.ClientAssertion = proof.Token;
    }

    private static Task Answer(HttpResponse response, int status)
    {
        response.StatusCode = status;
        return Task.CompletedTask;
    }
}
