using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Api.Platform;

/// <summary>
/// Recognizes a phone or a TV without an account. The cookie is protected, so nobody can make up another device's ID.
/// </summary>
public class Device(IDataProtectionProvider protection, IHostEnvironment environment)
{
    private static readonly object Known = new();
    private readonly IDataProtector protector = protection.CreateProtector("device");

    // Browsers accept a __Host- cookie only over HTTPS and only from this exact address.
    private string CookieName => environment.IsDevelopment() ? "device" : "__Host-device";

    public Guid? Find(HttpContext http)
    {
        if (!http.Items.TryGetValue(Known, out var known))
        {
            http.Items[Known] = known = Read(http.Request.Cookies[CookieName]);
        }

        return (Guid?)known;
    }

    public Guid FindOrIssue(HttpContext http)
    {
        if (Find(http) is { } known)
        {
            return known;
        }

        var id = Guid.NewGuid();
        http.Items[Known] = id;
        http.Response.Cookies.Append(CookieName, protector.Protect(id.ToString()), new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            MaxAge = TimeSpan.FromDays(30),
            Path = "/",
            SameSite = SameSiteMode.Lax,
            Secure = !environment.IsDevelopment(),
        });
        return id;
    }

    private Guid? Read(string? cookie)
    {
        try
        {
            return string.IsNullOrEmpty(cookie) ? null : Guid.Parse(protector.Unprotect(cookie));
        }
        catch (CryptographicException)
        {
            return null; // Changed by someone, or older than our keys. Treat it as a new device.
        }
    }
}
