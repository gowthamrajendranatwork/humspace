using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;

namespace Api.Platform;

public static class Security
{
    public static void AddSecurity(this WebApplicationBuilder builder)
    {
        builder.AddSignIn();

        // Deny by default. An endpoint is public only when it says AllowAnonymous.
        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireClaim("sub").Build());

        // Container Apps puts one proxy in front of the app. Trust only the address that proxy adds.
        builder.Services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.ForwardLimit = 1;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });

        builder.Services.AddSingleton<Device>();
        builder.Services.AddSingleton<Guesses>();

        // A party shares one internet address, and each phone asks for news every second. So count each person or
        // device on its own, and keep a much higher limit for the whole address against someone who throws cookies away.
        var perPerson = builder.Configuration.GetValue("RateLimit:PerMinute", 300);
        var perAddress = builder.Configuration.GetValue("RateLimit:PerAddressPerMinute", 3000);
        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PerMinute(perAddress, http => "address " + AddressOf(http)),
                PerMinute(perPerson, http =>
                    http.User.FindFirstValue("sub") is { } user ? "user " + user
                    : http.RequestServices.GetRequiredService<Device>().Find(http) is { } device ? "device " + device
                    : "address " + AddressOf(http)));
        });
    }

    public static string AddressOf(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static PartitionedRateLimiter<HttpContext> PerMinute(int limit, Func<HttpContext, string> who) =>
        PartitionedRateLimiter.Create<HttpContext, string>(http =>
            http.Request.Path.StartsWithSegments("/health", StringComparison.Ordinal)
                ? RateLimitPartition.GetNoLimiter("health")
                : RateLimitPartition.GetFixedWindowLimiter(
                    who(http), _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) }));

    public static void UseSecurity(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.Use((http, next) =>
        {
            var headers = http.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
            headers.CacheControl = "no-store";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            if (!app.Environment.IsDevelopment())
            {
                headers.StrictTransportSecurity = "max-age=31536000; includeSubDomains";
            }

            return next(http);
        });
        app.UseWebAssets();
        app.UseRouting(); // After the assets, which are skipped once an endpoint is chosen.
        app.UseAuthentication();
        app.UseForgeryProtection();
        app.UseRateLimiter();
        app.UseAuthorization();
    }
}
