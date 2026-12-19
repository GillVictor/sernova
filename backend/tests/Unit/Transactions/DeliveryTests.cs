using ServNova.Modules.Transactions.Domain;
using ServNova.SharedKernel;
using ServNova.Unit.Tests.SharedKernel;

namespace ServNova.Unit.Tests.Transactions;

/// <summary>The delivery's state machine (section 6; D78), without a database.</summary>
public sealed class DeliveryTests
{
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero));
    private readonly Guid _courier = Guid.NewGuid();

    private Delivery Published() => new(_clock, Guid.NewGuid(), " Marché Total ", Guid.NewGuid(), "12 rue Mbochi", Guid.NewGuid(), 1500, "XAF",
        _clock.GetUtcNow().AddHours(24), new byte[Delivery.SaltLength]);

    private static string CodeOf(Action action) => Assert.Throws<DomainException>(action).Code;

    [Fact]
    public void A_delivery_goes_from_the_first_courier_to_the_confirmed_handover()
    {
        var d = Published();
        Assert.Equal("Marché Total", d.PickupPoint);
        Assert.Equal(DeliveryState.PriseEnCharge, d.Claim(_clock, _courier).To);
        Assert.Equal("ALREADY_CLAIMED", CodeOf(() => d.Claim(_clock, Guid.NewGuid())));
        Assert.Equal("NOT_FOUND", CodeOf(() => d.PickUp(_clock, Guid.NewGuid())));
        Assert.Equal("INVALID_TRANSITION", CodeOf(() => d.Deliver(_clock, _courier)));
        d.PickUp(_clock, _courier);
        d.Deliver(_clock, _courier);
        Assert.Equal(DeliveryState.Confirmee, d.Confirm(_clock, _courier, codeMatches: true, maxAttempts: 5).To);
        Assert.True(d.IsFinal);
        Assert.Null(d.Cancel(_clock, "trop tard"));
    }

    [Fact]
    public void Wrong_codes_count_and_lock_the_handover()
    {
        var d = Published();
        d.Claim(_clock, _courier);
        d.PickUp(_clock, _courier);
        d.Deliver(_clock, _courier);
        Assert.Equal("INVALID_CODE", CodeOf(() => d.Confirm(_clock, _courier, false, 2)));
        Assert.Equal("CODE_LOCKED", CodeOf(() => d.Confirm(_clock, _courier, false, 2)));
        Assert.Equal("CODE_LOCKED", CodeOf(() => d.Confirm(_clock, _courier, true, 2)));
        Assert.Equal(2, d.CodeAttempts);
    }

    [Fact]
    public void An_untaken_delivery_expires_can_be_published_again_and_a_revocation_cancels_it()
    {
        var d = Published();
        Assert.Null(d.Expire(_clock));
        _clock.Advance(TimeSpan.FromHours(24));
        Assert.Equal("DELIVERY_EXPIRED", CodeOf(() => d.Claim(_clock, _courier)));
        Assert.Equal(DeliveryState.Expiree, d.Expire(_clock)!.To);
        Assert.Equal("DELIVERY_EXPIRED", CodeOf(() => d.Claim(_clock, _courier)));
        d.Republish(_clock, "Marché Total", _clock.GetUtcNow().AddHours(24));
        Assert.Equal("INVALID_TRANSITION", CodeOf(() => d.Republish(_clock, "x", _clock.GetUtcNow().AddHours(1))));
        d.Claim(_clock, _courier);
        Assert.Equal(DeliveryState.Annulee, d.Cancel(_clock, "Révoquée")!.To);
    }

    [Fact]
    public void Points_are_required_and_bounded()
    {
        Assert.Equal("VALIDATION_FAILED", CodeOf(() => _ = new Delivery(_clock, Guid.NewGuid(), " ", Guid.NewGuid(), "x", Guid.NewGuid(), 0, "XAF",
            _clock.GetUtcNow().AddHours(1), new byte[16])));
        Assert.Equal("VALIDATION_FAILED", CodeOf(() => _ = new Delivery(_clock, Guid.NewGuid(), "a", Guid.NewGuid(), new string('x', 301), Guid.NewGuid(), 0, "XAF",
            _clock.GetUtcNow().AddHours(1), new byte[16])));
    }
}
