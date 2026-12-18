namespace ServNova.Platform.Files;

/// <summary>
/// Who may read a file besides its owner. Files are private by default; each module that shows a file to
/// someone else registers a rule (an administrator who checks a verification, the other party of a prestation...).
/// </summary>
public interface IFileAccessRule
{
    Task<bool> AllowsAsync(StoredFile file, Guid readerId, IReadOnlySet<string> readerPermissions, CancellationToken cancellationToken);
}

/// <summary>Profile and article photos are shown to every signed-in user (OP-39).</summary>
public sealed class PublicPhotosRule : IFileAccessRule
{
    public Task<bool> AllowsAsync(StoredFile file, Guid readerId, IReadOnlySet<string> readerPermissions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        return Task.FromResult(file.Purpose is FilePurpose.PhotoArticle or FilePurpose.PhotoProfil);
    }
}

/// <summary>Verification documents are read by the administrators who decide them (profiles.verify).</summary>
public sealed class VerificationReviewersRule : IFileAccessRule
{
    public Task<bool> AllowsAsync(StoredFile file, Guid readerId, IReadOnlySet<string> readerPermissions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(readerPermissions);
        return Task.FromResult(file.Purpose == FilePurpose.Verification && readerPermissions.Contains("profiles.verify"));
    }
}
