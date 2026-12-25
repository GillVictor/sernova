using ServNova.SharedKernel;

namespace ServNova.Modules.Transactions.Domain;

#pragma warning disable CA1707
/// <summary>StatutLivraison (dictionary; D60; state machine, section 6).</summary>
public enum DeliveryState { EnAttenteLivreur, PriseEnCharge, Ramassee, Livree, Confirmee, Expiree, Annulee }
#pragma warning restore CA1707

/// <summary>A move of a delivery, for the history and the notifications.</summary>
public sealed record DeliveryTransition(DeliveryState? From, DeliveryState To, string? Reason = null);

/// <summary>
/// Livraison (dictionary; D60, D78): the delivery by ServNova of a sale. The seller declares the article ready, the
/// first courier whose coverage contains the pickup point takes it, picks it up, brings it and confirms the handover
/// with the code the client gives. The code itself is never stored: it is derived from a server key and
/// <see cref="CodeSalt"/> (D78), so the client can read it again and nobody can read it from the database.
/// </summary>
public sealed class Delivery : Entity
{
    public const int MaxPointLength = 300;
    public const int SaltLength = 16;

    private Delivery()
    {
    }

    public Delivery(TimeProvider clock, Guid prestationId, string pickupPoint, Guid pickupLocationId, string dropoffPoint, Guid dropoffLocationId,
        long fee, string currency, DateTimeOffset expiresAt, byte[] codeSalt)
        : base(clock)
    {
        ArgumentNullException.ThrowIfNull(codeSalt);
        PrestationId = prestationId;
        PickupPoint = Point(pickupPoint, "pickupNote");
        PickupLocationId = pickupLocationId;
        DropoffPoint = Point(dropoffPoint, "dropoffPoint");
        DropoffLocationId = dropoffLocationId;
        if (fee < 0)
            throw DomainException.Invalid("fee", FieldCodes.OutOfRange);
        Fee = fee;
        Currency = currency;
        Status = DeliveryState.EnAttenteLivreur;
        ExpiresAt = expiresAt;
        CodeSalt = codeSalt;
    }

    public Guid PrestationId { get; private set; }

    /// <summary>Required from PriseEnCharge (the courier's user id).</summary>
    public Guid? CourierId { get; private set; }

    public string PickupPoint { get; private set; } = null!;

    /// <summary>Locality of the pickup: the couriers' coverage is checked against it.</summary>
    public Guid PickupLocationId { get; private set; }

    public string DropoffPoint { get; private set; } = null!;

    public Guid DropoffLocationId { get; private set; }

    /// <summary>Flat fee of the zone, paid by the client to the courier (smallest unit of <see cref="Currency"/>).</summary>
    public long Fee { get; private set; }

    public string Currency { get; private set; } = null!;

    public DeliveryState Status { get; private set; }

    public byte[] CodeSalt { get; private set; } = null!;

    public int CodeAttempts { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ClaimedAt { get; private set; }

    public DateTimeOffset? PickedUpAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    public DateTimeOffset? ConfirmedAt { get; private set; }

    public int Version { get; private set; }

    public bool IsFinal => Status is DeliveryState.Confirmee or DeliveryState.Annulee;

    /// <summary>D90: the courier may share a position from the claim to the arrival, never outside.</summary>
    public bool IsTrackable => Status is DeliveryState.PriseEnCharge or DeliveryState.Ramassee;

    public bool IsAvailable(DateTimeOffset now) => Status == DeliveryState.EnAttenteLivreur && now < ExpiresAt;

    public Money FeeAmount => new(Fee, Currency);

    /// <summary>EP-098 again after an expiry: the seller publishes it once more, with a new deadline.</summary>
    public DeliveryTransition Republish(TimeProvider clock, string pickupPoint, DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (Status != DeliveryState.Expiree)
            throw new DomainException("INVALID_TRANSITION");
        PickupPoint = Point(pickupPoint, "pickupNote");
        ExpiresAt = expiresAt;
        return Move(clock, DeliveryState.EnAttenteLivreur);
    }

    /// <summary>EP-100: the first courier takes it (ALREADY_CLAIMED for the others, DELIVERY_EXPIRED past its deadline).</summary>
    public DeliveryTransition Claim(TimeProvider clock, Guid courierId)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (Status == DeliveryState.Expiree || (Status == DeliveryState.EnAttenteLivreur && clock.GetUtcNow() >= ExpiresAt))
            throw new DomainException("DELIVERY_EXPIRED");
        if (Status != DeliveryState.EnAttenteLivreur)
            throw new DomainException("ALREADY_CLAIMED");
        CourierId = courierId;
        ClaimedAt = clock.GetUtcNow();
        return Move(clock, DeliveryState.PriseEnCharge);
    }

    /// <summary>EP-101: the courier has the article.</summary>
    public DeliveryTransition PickUp(TimeProvider clock, Guid courierId)
    {
        ArgumentNullException.ThrowIfNull(clock);
        Expect(courierId, DeliveryState.PriseEnCharge);
        PickedUpAt = clock.GetUtcNow();
        return Move(clock, DeliveryState.Ramassee);
    }

    /// <summary>EP-102: the courier is at the client's place.</summary>
    public DeliveryTransition Deliver(TimeProvider clock, Guid courierId)
    {
        ArgumentNullException.ThrowIfNull(clock);
        Expect(courierId, DeliveryState.Ramassee);
        DeliveredAt = clock.GetUtcNow();
        return Move(clock, DeliveryState.Livree);
    }

    /// <summary>
    /// EP-103: the courier types the code the client gives. A wrong code counts (INVALID_CODE, then CODE_LOCKED once
    /// <paramref name="maxAttempts"/> is reached); the caller saves the count before answering.
    /// </summary>
    public DeliveryTransition Confirm(TimeProvider clock, Guid courierId, bool codeMatches, int maxAttempts)
    {
        ArgumentNullException.ThrowIfNull(clock);
        Expect(courierId, DeliveryState.Livree);
        if (CodeAttempts >= maxAttempts)
            throw new DomainException("CODE_LOCKED");
        if (!codeMatches)
        {
            CodeAttempts++;
            Version++;
            Touch(clock);
            throw new DomainException(CodeAttempts >= maxAttempts ? "CODE_LOCKED" : "INVALID_CODE");
        }

        ConfirmedAt = clock.GetUtcNow();
        return Move(clock, DeliveryState.Confirmee);
    }

    /// <summary>Scheduled task: nobody took it before its deadline.</summary>
    public DeliveryTransition? Expire(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return Status == DeliveryState.EnAttenteLivreur && clock.GetUtcNow() >= ExpiresAt ? Move(clock, DeliveryState.Expiree) : null;
    }

    /// <summary>The prestation was revoked (or an administrator cancels it): a delivery not confirmed yet stops.</summary>
    public DeliveryTransition? Cancel(TimeProvider clock, string? reason)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return IsFinal ? null : Move(clock, DeliveryState.Annulee, reason);
    }

    private void Expect(Guid courierId, DeliveryState from)
    {
        if (CourierId != courierId)
            throw new DomainException("NOT_FOUND");
        if (Status != from)
            throw new DomainException("INVALID_TRANSITION");
    }

    private DeliveryTransition Move(TimeProvider clock, DeliveryState to, string? reason = null)
    {
        var from = Status;
        Status = to;
        Version++;
        Touch(clock);
        return new DeliveryTransition(from, to, reason);
    }

    private static string Point(string? value, string field)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v))
            throw DomainException.Invalid(field, FieldCodes.Required);
        if (v.Length > MaxPointLength)
            throw DomainException.Invalid(field, FieldCodes.TooLong);
        return v;
    }
}
