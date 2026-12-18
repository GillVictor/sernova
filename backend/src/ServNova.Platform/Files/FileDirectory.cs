using Microsoft.EntityFrameworkCore;

namespace ServNova.Platform.Files;

public sealed class FileDirectory(IPlatformDb db) : IFileDirectory
{
    public Task<StoredFile?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Files.AsNoTracking().SingleOrDefaultAsync(f => f.Id == id, cancellationToken);
}
