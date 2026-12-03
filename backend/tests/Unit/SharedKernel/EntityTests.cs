using ServNova.SharedKernel;

namespace ServNova.Unit.Tests.SharedKernel;

/// <summary>Dictionary: every table has a primary key id (UUID v7) and the UTC dates created / modified.</summary>
public class EntityTests
{
    private sealed class Sample : Entity
    {
        public Sample(TimeProvider clock) : base(clock) { }

        public void Change(TimeProvider clock) => Touch(clock);
    }

    private static readonly DateTimeOffset Start = new(2026, 12, 1, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_entity_gets_a_version_7_id_and_both_dates_from_the_clock()
    {
        var entity = new Sample(new ManualTimeProvider(Start));

        Assert.Equal(7, entity.Id.Version);
        Assert.Equal(Start, entity.CreatedAt);
        Assert.Equal(Start, entity.ModifiedAt);
    }

    [Fact]
    public void Ids_follow_the_creation_order()
    {
        var clock = new ManualTimeProvider(Start);
        var first = new Sample(clock);
        clock.Advance(TimeSpan.FromMilliseconds(10));
        var second = new Sample(clock);

        // The text form of a version 7 id sorts like the creation time.
        Assert.True(string.CompareOrdinal(first.Id.ToString(), second.Id.ToString()) < 0);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void Two_entities_created_at_the_same_instant_still_get_different_ids()
    {
        var clock = new ManualTimeProvider(Start);

        Assert.NotEqual(new Sample(clock).Id, new Sample(clock).Id);
    }

    [Fact]
    public void Touch_moves_only_the_modification_date()
    {
        var clock = new ManualTimeProvider(Start);
        var entity = new Sample(clock);
        var id = entity.Id;

        clock.Advance(TimeSpan.FromMinutes(5));
        entity.Change(clock);

        Assert.Equal(id, entity.Id);
        Assert.Equal(Start, entity.CreatedAt);
        Assert.Equal(Start.AddMinutes(5), entity.ModifiedAt);
    }

    [Fact]
    public void Dates_are_in_UTC()
    {
        var local = new DateTimeOffset(2026, 12, 1, 10, 30, 0, TimeSpan.FromHours(1)); // same instant as 09:30 UTC
        var entity = new Sample(new ManualTimeProvider(local));

        Assert.Equal(TimeSpan.Zero, entity.CreatedAt.Offset);
        Assert.Equal(TimeSpan.Zero, entity.ModifiedAt.Offset);
    }

    [Fact]
    public void Two_entities_are_equal_when_they_have_the_same_id()
    {
        var entity = new Sample(new ManualTimeProvider(Start));

        Assert.True(entity.Equals(entity));
        Assert.False(entity.Equals(new Sample(new ManualTimeProvider(Start))));
        Assert.False(entity.Equals(null));
    }
}
