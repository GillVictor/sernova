using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServNova.Persistence;
using Testcontainers.PostgreSql;

namespace ServNova.Integration.Tests;

/// <summary>
/// A real PostgreSQL in a container (D36: never an in-memory database). Docker is required; the CI has it.
/// Every test asks for its own empty database, so tests never see each other's data.
/// </summary>
#pragma warning disable CA1001 // the container is released by DisposeAsync, the xUnit way
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public async Task DisposeAsync() => await _container.DisposeAsync();

    /// <summary>Creates a new, empty database and returns a context bound to it.</summary>
    public async Task<ServNovaDbContext> NewContextAsync() => ContextFor(await NewDatabaseAsync());

    /// <summary>Creates a new database with all the migrations applied and returns its connection string.</summary>
    public async Task<string> NewMigratedDatabaseAsync()
    {
        var connectionString = await NewDatabaseAsync();
        await using var context = ContextFor(connectionString);
        await context.Database.MigrateAsync();
        return connectionString;
    }

    /// <summary>A new context on an existing database (to read back with a context other than the one that wrote).</summary>
    public static ServNovaDbContext ContextFor(string connectionString) =>
        new(new DbContextOptionsBuilder<ServNovaDbContext>().UseServNovaPostgres(connectionString).Options);

    /// <summary>Creates a new, empty database and returns its connection string.</summary>
    public async Task<string> NewDatabaseAsync()
    {
        var name = "t_" + Guid.NewGuid().ToString("N"); // generated here, never user input

        await using (var admin = new NpgsqlConnection(_container.GetConnectionString()))
        {
            await admin.OpenAsync();
            await using var create = admin.CreateCommand();
#pragma warning disable CA2100 // the name is the GUID generated above
            create.CommandText = "CREATE DATABASE " + name;
#pragma warning restore CA2100
            await create.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }
}
