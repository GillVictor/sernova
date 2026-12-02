using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;
using ServNova.Persistence.Notifications;

namespace ServNova.Integration.Tests;

/// <summary>plan-S1, T1: the action log can be written; dictionary: append only, snake_case names, UTC dates.</summary>
public class ActionLogTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 8, 30, 0, TimeSpan.Zero);

    private static ActionRecord SampleRecord(Guid? actor) => new(
        actor, "permission.granted", "user", "0192f8e0-0000-7000-8000-000000000001",
        "{\"before\":[],\"after\":[\"categories.manage\"]}", "203.0.113.7");

    private static async Task WriteOneAsync(string connectionString, Guid? actor)
    {
        await using var context = PostgresFixture.ContextFor(connectionString);
        new EfActionLog(context, new ManualTimeProvider(Now)).Record(SampleRecord(actor));
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task A_recorded_action_is_stored_with_everything_that_was_given()
    {
        var connectionString = await postgres.NewMigratedDatabaseAsync();
        var actor = Guid.CreateVersion7();

        await WriteOneAsync(connectionString, actor);

        await using var reader = PostgresFixture.ContextFor(connectionString);
        var entry = await reader.Set<ActionLogEntry>().AsNoTracking().SingleAsync();
        Assert.Equal(actor, entry.ActorId);
        Assert.Equal("permission.granted", entry.Action);
        Assert.Equal("user", entry.ObjectType);
        Assert.Equal("0192f8e0-0000-7000-8000-000000000001", entry.ObjectId);
        Assert.Equal("203.0.113.7", entry.IpAddress);
        Assert.Equal(Now, entry.OccurredAt);
        Assert.Equal(TimeSpan.Zero, entry.OccurredAt.Offset);
        using var details = JsonDocument.Parse(entry.Details!); // jsonb may reorder keys and spaces, not the content
        Assert.Equal("categories.manage", details.RootElement.GetProperty("after")[0].GetString());
    }

    [Fact]
    public async Task The_action_of_the_system_has_no_actor()
    {
        var connectionString = await postgres.NewMigratedDatabaseAsync();

        await WriteOneAsync(connectionString, actor: null);

        await using var reader = PostgresFixture.ContextFor(connectionString);
        Assert.Null((await reader.Set<ActionLogEntry>().AsNoTracking().SingleAsync()).ActorId);
    }

    [Fact]
    public async Task Recording_alone_writes_nothing_until_the_unit_of_work_is_saved()
    {
        var connectionString = await postgres.NewMigratedDatabaseAsync();

        await using (var context = PostgresFixture.ContextFor(connectionString))
        {
            new EfActionLog(context, new ManualTimeProvider(Now)).Record(SampleRecord(Guid.CreateVersion7()));
            // no SaveChanges: the business change failed, so the log must not tell it happened
        }

        await using var reader = PostgresFixture.ContextFor(connectionString);
        Assert.Equal(0, await reader.Set<ActionLogEntry>().CountAsync());
    }

    [Fact]
    public async Task Table_and_columns_are_named_in_snake_case_with_UTC_timestamps()
    {
        var connectionString = await postgres.NewMigratedDatabaseAsync();
        await using var context = PostgresFixture.ContextFor(connectionString);

        var columns = await context.Database
            .SqlQuery<string>($"SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_schema = 'notifications' AND table_name = 'action_log'")
            .ToListAsync();
        Assert.Equal(
            ["action", "actor_id", "created_at", "details", "id", "ip_address", "modified_at", "object_id", "object_type", "occurred_at"],
            columns.OrderBy(c => c, StringComparer.Ordinal));

        var dateType = await context.Database
            .SqlQuery<string>($"SELECT data_type AS \"Value\" FROM information_schema.columns WHERE table_schema = 'notifications' AND table_name = 'action_log' AND column_name = 'occurred_at'")
            .SingleAsync();
        Assert.Equal("timestamp with time zone", dateType);

        var detailsType = await context.Database
            .SqlQuery<string>($"SELECT data_type AS \"Value\" FROM information_schema.columns WHERE table_schema = 'notifications' AND table_name = 'action_log' AND column_name = 'details'")
            .SingleAsync();
        Assert.Equal("jsonb", detailsType);
    }

    [Theory]
    [InlineData("UPDATE notifications.action_log SET action = 'tampered'")]
    [InlineData("DELETE FROM notifications.action_log")]
    [InlineData("TRUNCATE notifications.action_log")]
    public async Task The_database_refuses_to_change_or_remove_a_line(string forbiddenStatement)
    {
        var connectionString = await postgres.NewMigratedDatabaseAsync();
        await WriteOneAsync(connectionString, Guid.CreateVersion7());

        await using var context = PostgresFixture.ContextFor(connectionString);
        var error = await Assert.ThrowsAnyAsync<Exception>(() => context.Database.ExecuteSqlRawAsync(forbiddenStatement));

        Assert.Contains("append-only", error.ToString(), StringComparison.Ordinal);
        var entry = await context.Set<ActionLogEntry>().AsNoTracking().SingleAsync();
        Assert.Equal("permission.granted", entry.Action); // still there, still untouched
    }
}
