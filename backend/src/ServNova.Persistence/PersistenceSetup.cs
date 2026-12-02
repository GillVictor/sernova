using Microsoft.EntityFrameworkCore;

namespace ServNova.Persistence;

public static class PersistenceSetup
{
    /// <summary>The same PostgreSQL settings for the API, the tests and the migration tooling.</summary>
    public static DbContextOptionsBuilder UseServNovaPostgres(this DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"));
}
