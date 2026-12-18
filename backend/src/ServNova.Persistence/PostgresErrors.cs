using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServNova.Platform;

namespace ServNova.Persistence;

public sealed class PostgresErrors : IDatabaseErrors
{
    public bool IsUniqueViolation(DbUpdateException exception) =>
        exception?.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
