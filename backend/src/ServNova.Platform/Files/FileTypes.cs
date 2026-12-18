namespace ServNova.Platform.Files;

/// <summary>
/// Allowed types (contract, "Fichiers"), recognised from the first bytes of the content, never from the
/// name or the type the client declares.
/// </summary>
public static class FileTypes
{
    private static readonly (string Mime, string Extension, byte[] Magic)[] Known =
    [
        ("image/jpeg", ".jpg", [0xFF, 0xD8, 0xFF]),
        ("image/png", ".png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        ("application/pdf", ".pdf", "%PDF-"u8.ToArray()),
    ];

    /// <summary>The MIME type of the content, or null when it is not allowed. WebP: RIFF....WEBP.</summary>
    public static string? Detect(ReadOnlySpan<byte> head)
    {
        foreach (var (mime, _, magic) in Known)
            if (head.StartsWith(magic))
                return mime;
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8))
            return "image/webp";
        return null;
    }
}
