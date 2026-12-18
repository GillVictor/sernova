using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>
/// One-time code sent by SMS (D48): stored as an HMAC, 10 minutes, 5 attempts, one active code per
/// number and purpose (a new code replaces the previous one).
/// </summary>
public sealed class SmsCode : Entity
{
    public const int MaxAttempts = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(60);

    private SmsCode()
    {
    }

    public SmsCode(TimeProvider clock, string phone, SmsPurpose purpose, string codeHash)
        : base(clock)
    {
        Phone = phone;
        Purpose = purpose;
        CodeHash = codeHash;
        ExpiresAt = CreatedAt + Lifetime;
    }

    public string Phone { get; private set; } = null!;

    public SmsPurpose Purpose { get; private set; }

    public string CodeHash { get; private set; } = null!;

    public DateTimeOffset ExpiresAt { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    /// <summary>Checks a code; throws the contract's error when it is refused.</summary>
    public void Check(TimeProvider clock, string codeHash)
    {
        if (UsedAt is not null || Attempts >= MaxAttempts || clock.GetUtcNow() >= ExpiresAt)
            throw new DomainException("CODE_EXPIRED");

        if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.ASCII.GetBytes(CodeHash), System.Text.Encoding.ASCII.GetBytes(codeHash)))
        {
            Attempts++;
            Touch(clock);
            throw new DomainException(Attempts >= MaxAttempts ? "CODE_EXPIRED" : "CODE_INVALID");
        }

        UsedAt = clock.GetUtcNow();
        Touch(clock);
    }

    /// <summary>Replaced by a newer code: never usable again.</summary>
    public void Discard(TimeProvider clock)
    {
        UsedAt ??= clock.GetUtcNow();
        Touch(clock);
    }
}
