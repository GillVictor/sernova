using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>
/// D46: PBKDF2-HMAC-SHA512, 16-byte salt, versioned format <c>PBKDF2$sha512$&lt;iterations&gt;$&lt;salt&gt;$&lt;hash&gt;</c>,
/// constant-time comparison, no package.
/// </summary>
public sealed class PasswordHasher(IOptions<AuthSettings> settings)
{
    private const int SaltSize = 16;
    private const int HashSize = 64;
    private const string Prefix = "PBKDF2$sha512$";

    private readonly int _iterations = settings.Value.PasswordIterations;
    private readonly Lazy<string> _dummy = new(() => Hash(settings.Value.PasswordIterations, "dummy-password-for-timing"));

    public string Hash(string password) => Hash(_iterations, password);

    /// <summary>Checks a password. <paramref name="needsRehash"/> is true when the stored hash uses fewer iterations.</summary>
    public bool Verify(string password, string stored, out bool needsRehash)
    {
        needsRehash = false;
        var parts = stored.Split('$');
        if (parts.Length != 5 || parts[0] != "PBKDF2" || parts[1] != "sha512"
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations))
            return false;
        var salt = Convert.FromBase64String(parts[3]);
        var expected = Convert.FromBase64String(parts[4]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA512, expected.Length);
        var ok = CryptographicOperations.FixedTimeEquals(actual, expected);
        needsRehash = ok && iterations < _iterations;
        return ok;
    }

    /// <summary>Spends the same time as a real check, for an unknown phone number (same answer, same delay).</summary>
    public void VerifyDummy(string password) => Verify(password, _dummy.Value, out _);

    private static string Hash(int iterations, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA512, HashSize);
        return string.Create(CultureInfo.InvariantCulture, $"{Prefix}{iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}");
    }
}
