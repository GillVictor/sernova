using ServNova.Modules.Notifications.Domain;
using ServNova.Unit.Tests.SharedKernel;

namespace ServNova.Unit.Tests.Notifications;

/// <summary>Dictionary, JournalAction: actor (empty for the system), action, object type and id, date, details, IP.</summary>
public class ActionLogEntryTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);

    private static ActionLogEntry Valid(
        TimeProvider? clock = null,
        Guid? actor = null,
        string action = "permission.granted",
        string objectType = "user",
        string objectId = "0192f8e0-0000-7000-8000-000000000001",
        string? details = "{\"after\":[\"categories.manage\"]}",
        string? ip = "203.0.113.7") =>
        ActionLogEntry.Record(clock ?? new ManualTimeProvider(Start), actor, action, objectType, objectId, details, ip);

    [Fact]
    public void Keeps_what_was_recorded_and_takes_the_date_from_the_clock()
    {
        var actor = Guid.CreateVersion7();

        var entry = Valid(actor: actor);

        Assert.Equal(actor, entry.ActorId);
        Assert.Equal("permission.granted", entry.Action);
        Assert.Equal("user", entry.ObjectType);
        Assert.Equal("0192f8e0-0000-7000-8000-000000000001", entry.ObjectId);
        Assert.Equal("{\"after\":[\"categories.manage\"]}", entry.Details);
        Assert.Equal("203.0.113.7", entry.IpAddress);
        Assert.Equal(Start, entry.OccurredAt);
        Assert.Equal(7, entry.Id.Version);
    }

    [Fact]
    public void The_actor_is_empty_when_the_system_acts()
    {
        Assert.Null(Valid(actor: null).ActorId);
    }

    [Fact]
    public void Details_and_address_are_optional()
    {
        var entry = Valid(details: null, ip: null);

        Assert.Null(entry.Details);
        Assert.Null(entry.IpAddress);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Refuses_an_empty_action_object_type_or_object_id(string blank)
    {
        Assert.Throws<ArgumentException>(() => { _ = Valid(action: blank); });
        Assert.Throws<ArgumentException>(() => { _ = Valid(objectType: blank); });
        Assert.Throws<ArgumentException>(() => { _ = Valid(objectId: blank); });
    }

    [Fact]
    public void Refuses_values_longer_than_the_dictionary_allows()
    {
        Assert.Throws<ArgumentException>(() => { _ = Valid(action: new string('a', 61)); });
        Assert.Throws<ArgumentException>(() => { _ = Valid(objectType: new string('a', 41)); });
        Assert.Throws<ArgumentException>(() => { _ = Valid(objectId: new string('a', 37)); });
        Assert.Throws<ArgumentException>(() => { _ = Valid(ip: new string('1', 46)); });
    }

    [Fact]
    public void Accepts_values_at_the_exact_limit()
    {
        var entry = Valid(action: new string('a', 60), objectType: new string('b', 40), objectId: new string('c', 36), ip: new string('1', 45));

        Assert.Equal(60, entry.Action.Length);
    }

    [Fact]
    public void Details_must_be_valid_JSON()
    {
        Assert.Throws<ArgumentException>(() => { _ = Valid(details: "not json"); });
        Assert.Throws<ArgumentException>(() => { _ = Valid(details: "{\"open\":"); });
    }

    [Fact]
    public void Details_are_limited_to_2000_characters()
    {
        var atLimit = "\"" + new string('x', 1998) + "\""; // a JSON string of exactly 2000 characters
        var tooLong = "\"" + new string('x', 1999) + "\"";

        Assert.Equal(2000, Valid(details: atLimit).Details!.Length);
        Assert.Throws<ArgumentException>(() => { _ = Valid(details: tooLong); });
    }
}
