using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Catalog.Domain;
using ServNova.SharedKernel;

namespace ServNova.Modules.Matching.Domain;

#pragma warning disable CA1707
/// <summary>StatutCommande (dictionary; state machine, section 1).</summary>
public enum OrderStatus { EnAttente, Acceptee, Annulee, Expiree }
#pragma warning restore CA1707

/// <summary>LigneCommande (dictionary): an article and its price copied when ordering (smallest unit of the order's currency).</summary>
public sealed class OrderLine
{
    private OrderLine()
    {
    }

    public OrderLine(Guid itemId, string designation, int quantity, long unitPrice)
    {
        if (quantity is < 1 or > MaxQuantity)
            throw DomainException.Invalid("items.quantity", FieldCodes.OutOfRange);
        if (unitPrice < 0)
            throw DomainException.Invalid("items.unitPrice", FieldCodes.OutOfRange);
        ItemId = itemId;
        Designation = designation;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    public const int MaxQuantity = 99;

    public Guid OrderId { get; private set; }

    public Guid ItemId { get; private set; }

    /// <summary>Copied with the price, so that the order reads the same if the article is renamed.</summary>
    public string Designation { get; private set; } = null!;

    public int Quantity { get; private set; }

    public long UnitPrice { get; private set; }
}

/// <summary>What the client chose when ordering (EP-051), checked by <see cref="Order"/>.</summary>
public sealed record OrderChoices(
    HandoverMode? HandoverMode,
    string? Address,
    Guid? LocationId,
    DateTimeOffset? DesiredStart,
    PaymentMode PlannedPaymentMode,
    string? Details);

/// <summary>
/// Commande (dictionary; D56; state machine, section 1): the client's order of an offer, which the provider
/// accepts within delaiReponsePrestataire (48 h). Every status change goes through a method below.
/// </summary>
public sealed class Order : Entity
{
    public const int MaxReferenceLength = 20;
    public const int MaxTitleLength = 120;
    public const int MaxAddressLength = 300;
    public const int MaxDetailsLength = 1000;
    public const int MaxReasonLength = 300;

    private readonly List<OrderLine> _lines = [];

    private Order()
    {
    }

    public Order(
        TimeProvider clock, string reference, Guid offerId, string offerTitle, Guid clientId, Guid providerId, string currency,
        IEnumerable<OrderLine> lines, OrderChoices choices, DateTimeOffset expiresAt)
        : base(clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(lines);
        if (clientId == providerId)
            throw new DomainException("OWN_OFFER");
        var address = string.IsNullOrWhiteSpace(choices.Address) ? null : choices.Address.Trim();
        var details = string.IsNullOrWhiteSpace(choices.Details) ? null : choices.Details.Trim();
        if (address is { Length: > MaxAddressLength })
            throw DomainException.Invalid("address", FieldCodes.TooLong);
        if (details is { Length: > MaxDetailsLength })
            throw DomainException.Invalid("details", FieldCodes.TooLong);
        if (address is not null && choices.LocationId is null)
            throw DomainException.Invalid("locationId", FieldCodes.Required);
        if (choices.DesiredStart is { } start && start <= clock.GetUtcNow())
            throw DomainException.Invalid("desiredStart", FieldCodes.OutOfRange);
        Reference = reference;
        OfferId = offerId;
        OfferTitle = offerTitle.Length > MaxTitleLength ? offerTitle[..MaxTitleLength] : offerTitle;
        ClientId = clientId;
        ProviderId = providerId;
        Currency = currency;
        _lines.AddRange(lines);
        HandoverMode = choices.HandoverMode;
        Address = address;
        LocationId = choices.LocationId;
        DesiredStart = choices.DesiredStart?.ToUniversalTime();
        PlannedPaymentMode = choices.PlannedPaymentMode;
        Details = details;
        Status = OrderStatus.EnAttente;
        ExpiresAt = expiresAt;
    }

    public string Reference { get; private set; } = null!;

    public Guid OfferId { get; private set; }

    /// <summary>The offer's title when ordered (lists and notifications).</summary>
    public string OfferTitle { get; private set; } = null!;

    public Guid ClientId { get; private set; }

    public Guid ProviderId { get; private set; }

    /// <summary>Currency of the offer, for the lines and the terms.</summary>
    public string Currency { get; private set; } = null!;

    public IReadOnlyList<OrderLine> Lines => _lines;

    public HandoverMode? HandoverMode { get; private set; }

    public string? Address { get; private set; }

    public Guid? LocationId { get; private set; }

    public DateTimeOffset? DesiredStart { get; private set; }

    public PaymentMode PlannedPaymentMode { get; private set; }

    public string? Details { get; private set; }

    public OrderStatus Status { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public Guid? CancelledBy { get; private set; }

    public string? Reason { get; private set; }

    public int Version { get; private set; }

    /// <summary>The revoked prestation that this order resumes (D75); null for a first order.</summary>
    public Guid? ResumesPrestationId { get; private set; }

    public long LinesTotal => _lines.Sum(l => l.UnitPrice * l.Quantity);

    /// <summary>D75: links a new order to the revoked prestation it resumes; checked by the caller (same client, same provider).</summary>
    public void Resume(Guid prestationId) => ResumesPrestationId = prestationId;

    /// <summary>EnAttente to Acceptee (EP-052): the provider, before the deadline.</summary>
    public (OrderStatus From, OrderStatus To) Accept(TimeProvider clock, Guid actorId)
    {
        ExpectPending();
        if (actorId != ProviderId)
            throw new DomainException("FORBIDDEN");
        if (clock.GetUtcNow() >= ExpiresAt)
            throw new DomainException("RESPONSE_WINDOW_EXPIRED");
        return Move(clock, OrderStatus.Acceptee);
    }

    /// <summary>EnAttente to Annulee (EP-053): the provider declines, with a reason.</summary>
    public (OrderStatus From, OrderStatus To) Decline(TimeProvider clock, Guid actorId, string? reason)
    {
        ExpectPending();
        if (actorId != ProviderId)
            throw new DomainException("FORBIDDEN");
        if (string.IsNullOrWhiteSpace(reason))
            throw DomainException.Invalid("reason", FieldCodes.Required);
        reason = reason.Trim();
        if (reason.Length > MaxReasonLength)
            throw DomainException.Invalid("reason", FieldCodes.TooLong);
        CancelledBy = actorId;
        Reason = reason;
        return Move(clock, OrderStatus.Annulee);
    }

    /// <summary>EnAttente to Annulee (EP-054): the client withdraws the order.</summary>
    public (OrderStatus From, OrderStatus To) Cancel(TimeProvider clock, Guid actorId)
    {
        ExpectPending();
        if (actorId != ClientId)
            throw new DomainException("FORBIDDEN");
        CancelledBy = actorId;
        return Move(clock, OrderStatus.Annulee);
    }

    /// <summary>EnAttente to Expiree, by the platform once the deadline is passed.</summary>
    public (OrderStatus From, OrderStatus To) Expire(TimeProvider clock)
    {
        ExpectPending();
        if (clock.GetUtcNow() < ExpiresAt)
            throw new DomainException("INVALID_TRANSITION");
        return Move(clock, OrderStatus.Expiree);
    }

    private void ExpectPending()
    {
        if (Status != OrderStatus.EnAttente)
            throw new DomainException("INVALID_TRANSITION");
    }

    private (OrderStatus, OrderStatus) Move(TimeProvider clock, OrderStatus to)
    {
        var from = Status;
        Status = to;
        Version++;
        Touch(clock);
        return (from, to);
    }
}
