namespace ServNova.Platform.Files;

/// <summary>Section <c>Files</c>: storage folder, size limit and the key of the signed links (secret).</summary>
public sealed class FileSettings
{
    public const string Section = "Files";

    /// <summary>Local folder of the contents (V1: one API instance, D65). Outside the repository.</summary>
    public string Root { get; set; } = "storage/files";

    public long MaxBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>HMAC key of the signed links, base64, 32 bytes or more. Required in Production.</summary>
    public string? LinkKey { get; set; }

    public int LinkMinutes { get; set; } = 5;
}
