using Microsoft.EntityFrameworkCore;
using ServNova.Platform.Files;

namespace ServNova.Platform;

/// <summary>The transverse tables (schema <c>platform</c>), as the platform code sees them.</summary>
public interface IPlatformDb
{
    DbSet<PlatformParameter> Parameters { get; }

    DbSet<StoredFile> Files { get; }

    DbSet<Idempotency.IdempotencyRecord> IdempotencyRecords { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
