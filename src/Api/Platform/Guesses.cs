using System.Threading.RateLimiting;

namespace Api.Platform;

/// <summary>
/// Stops someone from trying codes until one works. It counts only wrong ones, per internet address, so a family
/// behind one address can join as fast as it likes.
/// </summary>
public sealed class Guesses(IConfiguration configuration) : IDisposable
{
    private readonly PartitionedRateLimiter<HttpContext> wrong = PartitionedRateLimiter.Create<HttpContext, string>(http =>
        RateLimitPartition.GetFixedWindowLimiter(
            Security.AddressOf(http),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = configuration.GetValue("RateLimit:WrongCodes", 30),
                Window = TimeSpan.FromMinutes(5),
            }));

    public bool UsedUp(HttpContext http) => wrong.GetStatistics(http) is { CurrentAvailablePermits: 0 };

    public void Missed(HttpContext http) => wrong.AttemptAcquire(http).Dispose();

    public void Dispose() => wrong.Dispose();
}
