using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Web;
using Azure.Core;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Api.IntegrationTests;

/// <summary>Stands in for Microsoft Entra, and for Google: says where to sign in, then swaps a code for an identity token.</summary>
internal sealed class FakeEntra : HttpMessageHandler
{
    public const string Authority = "https://entra.test";
    public const string ClientId = "web-client";
    public const string GoogleSecret = "google-secret";

    private readonly RsaSecurityKey key = new(RSA.Create(2048)) { KeyId = "key-1" };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        request.RequestUri!.AbsolutePath switch
        {
            "/.well-known/openid-configuration" => Json(new
            {
                issuer = Authority,
                authorization_endpoint = Authority + "/authorize",
                token_endpoint = Authority + "/token",
                jwks_uri = Authority + "/keys",
            }),
            "/keys" => Json(new { keys = new[] { PublicKey() } }),
            "/token" => Token(HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(cancellationToken))),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };

    // The test puts the user and the nonce in the code, because this fake remembers nothing.
    private HttpResponseMessage Token(System.Collections.Specialized.NameValueCollection form)
    {
        var proven = (form["client_assertion"] == FakeIdentity.Proof || form["client_secret"] == GoogleSecret) && !string.IsNullOrEmpty(form["code_verifier"]);
        if (!proven || form["code"]?.Split('|') is not [var user, var nonce])
        {
            return new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = JsonContent.Create(new { error = "invalid_client" }) };
        }

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Authority,
            Audience = ClientId,
            Subject = new ClaimsIdentity([new("sub", user), new("name", "Name of " + user), new("nonce", nonce), new("tid", "not needed"),
                new("email", user + "@test.example"), new("email_verified", user.StartsWith("unverified", StringComparison.Ordinal) ? "false" : "true", ClaimValueTypes.Boolean)]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
        });
        return Json(new { id_token = token, access_token = "unused", token_type = "Bearer", expires_in = 300 });
    }

    private object PublicKey()
    {
        var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(key);
        return new { kty = jwk.Kty, kid = jwk.Kid, use = "sig", n = jwk.N, e = jwk.E };
    }

    private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
}

/// <summary>Stands in for the managed identity that proves to Entra which app is asking.</summary>
internal sealed class FakeIdentity : TokenCredential
{
    public const string Proof = "managed-identity-token";

    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
        requestContext.Scopes is ["api://AzureADTokenExchange/.default"]
            ? new AccessToken(Proof, DateTimeOffset.UtcNow.AddHours(1))
            : throw new InvalidOperationException("Wrong scope");

    public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
        new(GetToken(requestContext, cancellationToken));
}
