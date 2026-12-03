using Microsoft.EntityFrameworkCore;

namespace ServNova.Persistence;

public static class PersistenceSetup
{
    /// <summary>The same PostgreSQL settings for the API, the tests and the migration tooling.</summary>
    public static DbContextOptionsBuilder UseServNovaPostgres(this DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"));

    /// <summary>Same settings, keeping the type of the context so that <c>.Options</c> is a <c>DbContextOptions&lt;TContext&gt;</c>.</summary>
    public static DbContextOptionsBuilder<TContext> UseServNovaPostgres<TContext>(
        this DbContextOptionsBuilder<TContext> options, string connectionString)
        where TContext : DbContext =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"));
}
