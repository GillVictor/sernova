using System.Collections.Frozen;
using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>D46: 10 to 128 characters, no composition rule, not a common password, not the phone number.</summary>
public static class PasswordPolicy
{
    public const int MinLength = 10;
    public const int MaxLength = 128;

    private static readonly FrozenSet<string> Common = Load();

    /// <summary>Throws VALIDATION_FAILED on <paramref name="field"/> when the password is refused.</summary>
    public static void Check(string password, string phone, string field = "password")
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(phone);
        if (password.Length < MinLength)
            throw DomainException.Invalid(field, FieldCodes.TooShort);
        if (password.Length > MaxLength)
            throw DomainException.Invalid(field, FieldCodes.TooLong);
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        var national = digits.Length > 9 ? digits[^9..] : digits; // the number as people write it, without the country code
        if (Common.Contains(password.ToLowerInvariant())
            || (national.Length >= 6 && password.Contains(national, StringComparison.Ordinal)))
            throw DomainException.Invalid(field, FieldCodes.NotAllowed);
    }

    private static FrozenSet<string> Load()
    {
        using var stream = typeof(PasswordPolicy).Assembly.GetManifestResourceStream("ServNova.Modules.Accounts.common-passwords.txt")
            ?? throw new InvalidOperationException("common-passwords.txt is not embedded.");
        using var reader = new StreamReader(stream);
        var words = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
            if (line.Length > 0 && line[0] != '#')
                words.Add(line.Trim());
        return words.ToFrozenSet(StringComparer.Ordinal);
    }
}
