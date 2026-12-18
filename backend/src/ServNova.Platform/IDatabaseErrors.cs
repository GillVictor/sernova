using Microsoft.EntityFrameworkCore;

namespace ServNova.Platform;

/// <summary>Reads a database error without the modules depending on the PostgreSQL provider (D64).</summary>
public interface IDatabaseErrors
{
    /// <summary>True when the save broke a unique index (two requests creating the same thing at the same time).</summary>
    bool IsUniqueViolation(DbUpdateException exception);
}
