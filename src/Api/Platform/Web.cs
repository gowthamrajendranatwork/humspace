using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.FileProviders;

namespace Api.Platform;

/// <summary>Serves the React app that the Dockerfile builds into wwwroot.</summary>
public static class Web
{
    public static void AddWeb(this WebApplicationBuilder builder) =>
        // Only files that are the same for everyone. Compressing personal data over HTTPS can leak it.
        builder.Services.AddResponseCompression(o =>
        {
            o.EnableForHttps = true;
            o.MimeTypes = ["text/javascript", "text/css", "image/svg+xml"];
            o.Providers.Add<BrotliCompressionProvider>();
            o.Providers.Add<GzipCompressionProvider>();
        });

    /// <summary>Goes before sign-in, because the sign-in page needs these files too.</summary>
    public static void UseWebAssets(this WebApplication app)
    {
        var folder = Path.Combine(app.Environment.WebRootPath ?? "", "assets");
        if (!Directory.Exists(folder))
        {
            return;
        }

        app.UseResponseCompression();
        app.UseStaticFiles(new StaticFileOptions
        {
            RequestPath = "/assets",
            FileProvider = new PhysicalFileProvider(folder),
            OnPrepareResponse = c =>
            {
                var headers = c.Context.Response.Headers;
                headers.CacheControl = "public, max-age=31536000, immutable"; // A changed file gets a new name.
                headers.AccessControlAllowOrigin = "*"; // Loaded from the version's own address. See MapWeb.
                headers["Cross-Origin-Resource-Policy"] = "cross-origin";
            },
        });
    }

    /// <summary>
    /// During a release, two versions share the site's address. A page from the new one could ask the old one for a
    /// script it does not have. So each page loads its files from its own version's address: Web:AssetOrigin.
    /// </summary>
    public static void MapWeb(this WebApplication app)
    {
        var origin = app.Configuration["Web:AssetOrigin"] ?? "";
        var file = Path.Combine(app.Environment.WebRootPath ?? "", "index.html");
        var page = File.Exists(file)
            ? File.ReadAllText(file).Replace("=\"./", $"=\"{origin}/", StringComparison.Ordinal)
            : "The web app is not built. Run it with: cd src/Web && npm run dev";
        var policy = $"default-src 'none'; script-src 'self' {origin}; style-src 'self' {origin}; img-src 'self' data: {origin}; " +
            $"font-src 'self' {origin}; connect-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

        app.MapFallback("/api/{**path}", () => TypedResults.NotFound());
        app.MapFallback("/assets/{**path}", () => TypedResults.NotFound()).AllowAnonymous();

        // Any other address is a screen in the web app, which has its own "not found" page.
        app.MapFallback("{*path:nonfile}", (HttpResponse response) =>
        {
            response.Headers.ContentSecurityPolicy = policy;
            response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
            return TypedResults.Content(page, "text/html; charset=utf-8");
        }).WithMetadata(new HttpMethodMetadata(["GET", "HEAD"])).AllowAnonymous();
    }
}
