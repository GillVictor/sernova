using ServNova.Modules.Transactions.Domain;
using ServNova.SharedKernel;

namespace ServNova.Unit.Tests.Transactions;

/// <summary>D90: what the courier's phone sends is checked before it is kept.</summary>
public sealed class CourierPositionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_position_keeps_the_point_the_rounded_accuracy_and_the_server_time()
    {
        var p = new CourierPosition(Guid.CreateVersion7(), -4.2634, 15.2429, 12.2, Now);
        Assert.Equal((-4.2634, 15.2429, 13, Now), (p.Latitude, p.Longitude, p.AccuracyMeters, p.ReceivedAt));
        Assert.Null(new CourierPosition(Guid.CreateVersion7(), 0, 0, null, Now).AccuracyMeters);
        Assert.Equal(CourierPosition.MaxAccuracyMeters, new CourierPosition(Guid.CreateVersion7(), 0, 0, 1e12, Now).AccuracyMeters);
    }

    [Theory]
    [InlineData(null, 15.0, 5.0)]
    [InlineData(-4.0, null, 5.0)]
    [InlineData(90.1, 15.0, 5.0)]
    [InlineData(-4.0, -180.1, 5.0)]
    [InlineData(double.NaN, 15.0, 5.0)]
    [InlineData(-4.0, 15.0, -1.0)]
    public void An_impossible_position_is_refused(double? lat, double? lng, double? accuracy) =>
        Assert.Equal("VALIDATION_FAILED", Assert.Throws<DomainException>(() => new CourierPosition(Guid.CreateVersion7(), lat, lng, accuracy, Now)).Code);
}
