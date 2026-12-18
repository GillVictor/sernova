using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>
/// Utilisateur (dictionary): one account per person (D01). Client always; Prestataire and Livreur come
/// from an active profile (D19, D61). The password hash never leaves this class through the API.
/// </summary>
public sealed class User : Entity
{
    public const int MaxDisplayNameLength = 60;
    public const int MaxEmailLength = 254;

    private User()
    {
    }

    public User(TimeProvider clock, string phone, string displayName, string language, Guid countryId, string passwordHash, string? email)
        : base(clock)
    {
        Phone = phone;
        DisplayName = displayName;
        Language = language;
        CountryId = countryId;
        PasswordHash = passwordHash;
        Email = email;
        Status = AccountStatus.Actif;
    }

    public string Phone { get; private set; } = null!;

    public string? Email { get; private set; }

    public string DisplayName { get; private set; } = null!;

    public string Language { get; private set; } = "fr";

    public AccountStatus Status { get; private set; }

    public string PasswordHash { get; private set; } = null!;

    public bool PhoneVerified { get; private set; }

    public bool EmailVerified { get; private set; }

    public Guid? CountryId { get; private set; }

    public DateTimeOffset? LastLoginAt { get; private set; }

    /// <summary>Mode préféré (D62), taken as the planned mode of each new order.</summary>
    public PaymentMode? PreferredPaymentMode { get; private set; }

    /// <summary>A sign-up again on a number that was never verified: the details are replaced.</summary>
    public void RestartSignup(TimeProvider clock, string displayName, string language, Guid countryId, string passwordHash, string? email)
    {
        if (PhoneVerified)
            throw new InvalidOperationException("A verified account is never overwritten.");
        DisplayName = displayName;
        Language = language;
        CountryId = countryId;
        PasswordHash = passwordHash;
        Email = email;
        Touch(clock);
    }

    public void VerifyPhone(TimeProvider clock)
    {
        PhoneVerified = true;
        Touch(clock);
    }

    public void LoggedIn(TimeProvider clock)
    {
        LastLoginAt = clock.GetUtcNow();
        Touch(clock);
    }

    public void ChangePassword(TimeProvider clock, string passwordHash)
    {
        PasswordHash = passwordHash;
        Touch(clock);
    }

    public void Rename(TimeProvider clock, string displayName)
    {
        DisplayName = displayName;
        Touch(clock);
    }

    public void ChangeLanguage(TimeProvider clock, string language)
    {
        Language = language;
        Touch(clock);
    }

    /// <summary>A new (or removed) address is never verified (OP-48).</summary>
    public void ChangeEmail(TimeProvider clock, string? email)
    {
        if (string.Equals(Email, email, StringComparison.OrdinalIgnoreCase))
            return;
        Email = email;
        EmailVerified = false;
        Touch(clock);
    }

    public void PreferPaymentMode(TimeProvider clock, PaymentMode mode)
    {
        PreferredPaymentMode = mode;
        Touch(clock);
    }

    public void Suspend(TimeProvider clock)
    {
        Status = AccountStatus.Suspendu;
        Touch(clock);
    }

    public void Reactivate(TimeProvider clock)
    {
        Status = AccountStatus.Actif;
        Touch(clock);
    }
}
