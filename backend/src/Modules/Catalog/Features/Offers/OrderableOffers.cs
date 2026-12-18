using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Catalog.Contracts;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Catalog.Infrastructure;

namespace ServNova.Modules.Catalog.Features.Offers;

/// <summary>Implements the Catalog side of an order: the offer, its articles and the rule « offre valable ».</summary>
public sealed class OrderableOffers(ICatalogDb db, OfferAvailability availability) : IOrderableOffers
{
    public async Task<OrderableOffer?> FindAsync(Guid offerId, CancellationToken cancellationToken = default)
    {
        var offer = await db.Offers.AsNoTracking().Include(o => o.Items).SingleOrDefaultAsync(o => o.Id == offerId, cancellationToken);
        if (offer is null)
            return null;
        var available = await availability.IsAvailableAsync(offer, cancellationToken);
        return new OrderableOffer(offer.Id, offer.ProviderId, offer.Title, offer.Type, offer.Modality, offer.PricingMode, offer.Price,
            offer.Currency, offer.DeliveryFee, offer.HandoverModes.ToList(), available,
            offer.Items.Select(i => new OrderableItem(i.Id, i.Designation, i.Price, i.Available)).ToList());
    }
}

public sealed class SlotBook(ICatalogDb db, TimeProvider clock) : ISlotBook
{
    public Task<bool> IsTakenAsync(Guid providerId, DateTimeOffset start, CancellationToken cancellationToken = default) =>
        db.Slots.AnyAsync(s => s.ProviderId == providerId && s.Start <= start && start < s.End && s.State == SlotState.Reserve, cancellationToken);

    public async Task<Guid?> ReserveAsync(Guid providerId, DateTimeOffset start, CancellationToken cancellationToken = default)
    {
        var slot = await db.Slots.SingleOrDefaultAsync(s => s.ProviderId == providerId && s.Start <= start && start < s.End, cancellationToken);
        if (slot is null)
            return null;
        slot.Reserve(clock);
        return slot.Id;
    }

    public async Task ReleaseAsync(Guid slotId, CancellationToken cancellationToken = default)
    {
        var slot = await db.Slots.SingleOrDefaultAsync(s => s.Id == slotId, cancellationToken);
        slot?.Release(clock);
    }
}
