using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>
/// A refresh token (D47), stored as its SHA-256 hash. Tokens of one sign-in form a family: each use
/// replaces the token (rotation); presenting a token already replaced revokes the whole family.
/// </summary>
public sealed class RefreshToken : Entity
{
    private RefreshToken()
    {
    }

    public RefreshToken(TimeProvider clock, Guid userId, string tokenHash, Guid familyId, DateTimeOffset expiresAt)
        : base(clock)
    {
        UserId = userId;
        TokenHash = tokenHash;
        FamilyId = familyId;
        ExpiresAt = expiresAt;
    }

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; } = null!;

    public Guid FamilyId { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? Device { get; private set; }

    public Guid? ReplacedById { get; private set; }

    public bool IsExpired(TimeProvider clock) => clock.GetUtcNow() >= ExpiresAt;

    public void ReplaceBy(TimeProvider clock, Guid nextId)
    {
        ReplacedById = nextId;
        RevokedAt = clock.GetUtcNow();
        Touch(clock);
    }

    public void Revoke(TimeProvider clock)
    {
        if (RevokedAt is not null)
            return;
        RevokedAt = clock.GetUtcNow();
        Touch(clock);
    }
}
