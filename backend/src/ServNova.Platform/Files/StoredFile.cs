using ServNova.SharedKernel;

namespace ServNova.Platform.Files;

/// <summary>What a file is for: it sets who may read it (files are private by default).</summary>
#pragma warning disable CA1707
public enum FilePurpose { Verification, Justificatif, PhotoArticle, PhotoProfil, PieceLitige }
#pragma warning restore CA1707

/// <summary>Fichier (dictionary): an uploaded file. The content lives in <see cref="IFileStorage"/>.</summary>
public sealed class StoredFile : Entity
{
    private StoredFile()
    {
    }

    public StoredFile(TimeProvider clock, Guid ownerId, FilePurpose purpose, string storageKey, string originalName, string mimeType, long sizeBytes, string sha256)
        : base(clock)
    {
        OwnerId = ownerId;
        Purpose = purpose;
        StorageKey = storageKey;
        OriginalName = originalName;
        MimeType = mimeType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
    }

    public Guid OwnerId { get; private set; }

    public FilePurpose Purpose { get; private set; }

    public string StorageKey { get; private set; } = null!;

    public string OriginalName { get; private set; } = null!;

    public string MimeType { get; private set; } = null!;

    public long SizeBytes { get; private set; }

    public string Sha256 { get; private set; } = null!;
}

/// <summary>Where file contents are kept (local disk in V1, object storage later).</summary>
public interface IFileStorage
{
    Task SaveAsync(string key, Stream content, CancellationToken cancellationToken = default);

    Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>Read access to files for the modules (an owner check before linking a file to an object).</summary>
public interface IFileDirectory
{
    Task<StoredFile?> FindAsync(Guid id, CancellationToken cancellationToken = default);
}
