using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace ServNova.SharedKernel.Pagination;

/// <summary>
/// The opaque <c>cursor</c> of a page: URL-safe text that wraps a sort key. It is not a secret and gives
/// no access: the server still checks everything. A checksum only lets us refuse a cursor that was cut
/// or damaged instead of silently returning a wrong page.
/// </summary>
public static class Cursor
{
    private const string Version = "v1";

    public static string Encode(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var text = Version + "." + Checksum(payload) + "." + payload;
        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>False, without an exception, when the cursor is missing, damaged or not ours.</summary>
    public static bool TryDecode(string? cursor, out string? payload)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(cursor)) return false;

        string text;
        try
        {
            text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(Base64Url.DecodeFromChars(cursor));
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
            return false;
        }

        var parts = text.Split('.', 3);
        if (parts.Length != 3 || parts[0] != Version || parts[1] != Checksum(parts[2])) return false;

        payload = parts[2];
        return true;
    }

    // FNV-1a, 32 bits: detects damage, not an attack.
    private static string Checksum(string payload)
    {
        var hash = 2166136261u;
        foreach (var b in Encoding.UTF8.GetBytes(payload))
            hash = unchecked((hash ^ b) * 16777619u);
        return hash.ToString("x8", CultureInfo.InvariantCulture);
    }
}
