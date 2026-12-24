using ServNova.Modules.Catalog.Domain;
using ServNova.SharedKernel;

namespace ServNova.Modules.Catalog.Contracts;

/// <summary>An article of an offer, as an order copies it (price in the smallest unit of the offer's currency).</summary>
public sealed record OrderableItem(Guid Id, string Designation, long Price, bool Available);

/// <summary>
/// What the Matching module needs to take an order (state machine, creation of an order): the offer as it is now,
/// and whether it is « valable » (contract, "Visibilité").
/// </summary>
public sealed record OrderableOffer(
    Guid Id,
    Guid ProviderId,
    string Title,
    OfferType Type,
    Modality Modality,
    PricingMode PricingMode,
    Money? Price,
    string Currency,
    Money? DeliveryFee,
    IReadOnlyList<HandoverMode> HandoverModes,
    bool Available,
    IReadOnlyList<OrderableItem> Items);

public interface IOrderableOffers
{
    /// <summary>The offer, or null when it does not exist.</summary>
    Task<OrderableOffer?> FindAsync(Guid offerId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The provider's slots seen by a prestation (D18, D72): the slot that contains the start of a prestation is
/// reserved when the prestation is scheduled and freed when it is revoked. A start outside every slot reserves
/// nothing (the provider did not publish availabilities). Changes join the caller's unit of work.
/// </summary>
public interface ISlotBook
{
    /// <summary>True when the slot that contains <paramref name="start"/> is already reserved.</summary>
    Task<bool> IsTakenAsync(Guid providerId, DateTimeOffset start, CancellationToken cancellationToken = default);

    /// <summary>Reserves the free slot that contains <paramref name="start"/>; null when there is none; SLOT_TAKEN when it is reserved.</summary>
    Task<Guid?> ReserveAsync(Guid providerId, DateTimeOffset start, CancellationToken cancellationToken = default);

    Task ReleaseAsync(Guid slotId, CancellationToken cancellationToken = default);
}
