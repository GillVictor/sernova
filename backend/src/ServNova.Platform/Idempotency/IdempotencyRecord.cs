using ServNova.SharedKernel;

namespace ServNova.Platform.Idempotency;

/// <summary>
/// The first answer to a creation sent with an <c>Idempotency-Key</c> (contract, "Idempotence"), kept 24 h: the
/// same key with the same request gets the same answer, without creating twice; with another request, 422
/// IDEMPOTENCY_KEY_REUSED. Keys are per user.
/// </summary>
public sealed class IdempotencyRecord : Entity
{
    public const int MaxKeyLength = 100;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private IdempotencyRecord()
    {
    }

    public IdempotencyRecord(TimeProvider clock, Guid userId, string key, string requestHash, int statusCode, string responseBody)
        : base(clock)
    {
        UserId = userId;
        Key = key;
        RequestHash = requestHash;
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }

    public Guid UserId { get; private set; }

    public string Key { get; private set; } = null!;

    /// <summary>SHA-256 of the route and of the bound request, hexadecimal.</summary>
    public string RequestHash { get; private set; } = null!;

    public int StatusCode { get; private set; }

    public string ResponseBody { get; private set; } = null!;
}
