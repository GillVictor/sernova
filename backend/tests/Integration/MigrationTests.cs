using Microsoft.EntityFrameworkCore;
using ServNova.SharedKernel;

namespace ServNova.Integration.Tests;

/// <summary>plan-S1, T1: the migrations apply on a new database.</summary>
public class MigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task A_new_database_gets_the_six_module_schemas()
    {
        await using var context = await postgres.NewContextAsync();

        await context.Database.MigrateAsync();

        var schemas = await context.Database
            .SqlQuery<string>($"SELECT schema_name AS \"Value\" FROM information_schema.schemata")
            .ToListAsync();
        foreach (var expected in ModuleSchemas.All)
            Assert.Contains(expected, schemas);
    }

    [Fact]
    public async Task Applying_the_migrations_twice_changes_nothing()
    {
        await using var context = await postgres.NewContextAsync();

        await context.Database.MigrateAsync();
        await context.Database.MigrateAsync();

        var applied = (await context.Database.GetAppliedMigrationsAsync()).ToList();
        Assert.Equal(15, applied.Count);
        Assert.EndsWith("_Initial", applied[0], StringComparison.Ordinal);
        Assert.EndsWith("_AddActionLog", applied[1], StringComparison.Ordinal);
        Assert.EndsWith("_AddAccountsCatalogAndPlatform", applied[2], StringComparison.Ordinal);
        Assert.EndsWith("_AddOffersSlotsAndNotifications", applied[3], StringComparison.Ordinal);
        Assert.EndsWith("_AddOrdersAndPrestations", applied[4], StringComparison.Ordinal);
        Assert.EndsWith("_AddRequestPlace", applied[10], StringComparison.Ordinal);
        Assert.EndsWith("_AddMessages", applied[11], StringComparison.Ordinal);
        Assert.EndsWith("_AddCourierPositions", applied[12], StringComparison.Ordinal);
        Assert.EndsWith("_AddQuotes", applied[13], StringComparison.Ordinal);
        Assert.EndsWith("_AddCountryMobileOperators", applied[14], StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_migration_history_table_is_named_in_snake_case()
    {
        await using var context = await postgres.NewContextAsync();

        await context.Database.MigrateAsync();

        var tables = await context.Database
            .SqlQuery<string>($"SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public'")
            .ToListAsync();
        Assert.Contains("__ef_migrations_history", tables);
    }

    [Fact]
    public async Task The_model_has_no_change_waiting_for_a_migration()
    {
        await using var context = await postgres.NewContextAsync();

        // Fails when someone changes an entity without adding the migration (or edits the snapshot by hand).
        Assert.False(context.Database.HasPendingModelChanges());
    }
}
