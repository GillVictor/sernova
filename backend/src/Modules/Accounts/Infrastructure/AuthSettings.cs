namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>Section <c>Auth</c> (environment variables <c>Auth__…</c>). Secrets never live in the repository.</summary>
public sealed class AuthSettings
{
    public const string Section = "Auth";

    /// <summary>HMAC-SHA256 key of the access tokens, base64, at least 32 bytes (D47).</summary>
    public string? SigningKey { get; set; }

    /// <summary>Key identifier written in the token header (<c>kid</c>), for a future rotation.</summary>
    public string KeyId { get; set; } = "k1";

    public string Issuer { get; set; } = "servnova";

    public string Audience { get; set; } = "servnova";

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 30;

    /// <summary>Pepper of the SMS code hashes, base64, at least 32 bytes (D48).</summary>
    public string? SmsCodePepper { get; set; }

    /// <summary>PBKDF2 iterations (D46). Raising it rehashes passwords at the next login.</summary>
    public int PasswordIterations { get; set; } = 210_000;

    /// <summary>Failed logins allowed per phone number in <see cref="LoginWindowMinutes"/> (OP-38).</summary>
    public int LoginFailuresPerPhone { get; set; } = 5;

    public int LoginWindowMinutes { get; set; } = 15;

    /// <summary>SMS codes sent per phone number per hour (OP-38).</summary>
    public int SmsPerPhonePerHour { get; set; } = 3;
}
