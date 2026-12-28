using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using Azure.Core;
using Azure.Identity;

namespace Api.Analysis;

public record TextAnalysis(
    [property: JsonPropertyName("words")] int Words,
    [property: JsonPropertyName("sentences")] int Sentences,
    [property: JsonPropertyName("top_terms")] IReadOnlyList<string> TopTerms);

/// <summary>Calls the private Python service.</summary>
public class AnalysisClient(HttpClient http)
{
    public async Task<TextAnalysis> AnalyzeAsync(string text, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync("analyze", new { text }, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<TextAnalysis>(cancellationToken)
            ?? throw new InvalidOperationException("The analysis service returned an empty body.");
    }
}

/// <summary>Proves the caller is this API: a managed identity token in Azure, a shared development token locally.</summary>
public class ServiceTokenHandler(IConfiguration configuration) : DelegatingHandler
{
    private static readonly DefaultAzureCredential Credential = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var scope = configuration["Analysis:Scope"];
        var token = string.IsNullOrEmpty(scope)
            ? configuration["Analysis:DevToken"]
            : (await Credential.GetTokenAsync(new TokenRequestContext([scope]), cancellationToken)).Token;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, cancellationToken);
    }
}

public static class AnalysisSetup
{
    public static void AddAnalysisClient(this WebApplicationBuilder builder)
    {
        var baseUrl = builder.Configuration["Analysis:BaseUrl"]
            ?? throw new InvalidOperationException("Set Analysis__BaseUrl. See .env.example.");

        builder.Services.AddTransient<ServiceTokenHandler>();
        var client = builder.Services.AddHttpClient<AnalysisClient>(c => c.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"));

        // Adds timeouts, retries with jitter and a circuit breaker. Retrying is safe because analysis changes nothing.
        client.AddStandardResilienceHandler();
        client.AddHttpMessageHandler<ServiceTokenHandler>();
    }
}
