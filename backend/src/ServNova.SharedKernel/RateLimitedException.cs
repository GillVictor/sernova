namespace ServNova.SharedKernel;

/// <summary>A business rate limit (per phone number, OP-38): 429 RATE_LIMITED with a Retry-After header.</summary>
public sealed class RateLimitedException(TimeSpan retryAfter) : DomainException("RATE_LIMITED")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}
