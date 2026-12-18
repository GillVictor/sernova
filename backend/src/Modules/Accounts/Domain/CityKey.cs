using System.Globalization;
using System.Text;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>
/// Normalised key of a city (plan S1, T2): no accents, lower case, no dash, apostrophe or space.
/// "Pointe-Noire", "Pointe Noire" and "pointe noire" all give "pointenoire".
/// </summary>
public static class CityKey
{
    public static string Of(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var builder = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsLetterOrDigit(c))
                builder.Append(char.ToLowerInvariant(c));
        }

        if (builder.Length == 0)
            throw new ArgumentException("A city name has at least one letter or digit.", nameof(value));
        return builder.ToString();
    }
}
