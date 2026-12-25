using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Catalog.Contracts;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Matching.Domain;
using ServNova.Modules.Matching.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Modules.Transactions.Domain;
using ServNova.Modules.Transactions.Features.Prestations;
using ServNova.Modules.Transactions.Features.Quotes;
using ServNova.Platform;
using ServNova.Platform.Idempotency;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Matching.Features.Orders;

public sealed record OrderLineView(Guid ItemId, string Designation, int Quantity, Money UnitPrice);

/// <summary>
/// Schema order (EP-051 to EP-054, EP-116, EP-117). The provider sees the client's address only once the order is
/// accepted (AGENTS.md: no precise home shown before it is needed); before, the locality only.
/// </summary>
public sealed record OrderView(
    Guid Id, string Reference, Guid OfferId, string Title, OrderStatus Status, string Role, string? CounterpartName,
    IReadOnlyList<OrderLineView> Lines, Money? LinesTotal, HandoverMode? HandoverMode, string? Address, Guid? LocationId, string? LocationName,
    DateTimeOffset? DesiredStart, PaymentMode PlannedPaymentMode, string? Details, DateTimeOffset ExpiresAt, string? CancelledBy, string? Reason,
    Guid? PrestationId, int Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, Guid? ResumesPrestationId = null);

public sealed class OrderViewer(IUserDirectory users, IProviderDirectory providers, IPrestationOpener prestations)
{
    public async Task<IReadOnlyList<OrderView>> ViewAsync(IReadOnlyList<Order> orders, Guid viewerId, CancellationToken cancellationToken)
    {
        var clientCards = await users.CardsAsync(orders.Where(o => o.ClientId != viewerId).Select(o => o.ClientId).Distinct().ToList(), cancellationToken);
        var providerCards = await providers.CardsAsync(orders.Where(o => o.ProviderId != viewerId).Select(o => o.ProviderId).Distinct().ToList(), cancellationToken);
        var places = await users.LocationLabelsAsync(orders.Select(o => o.LocationId).OfType<Guid>().Distinct().ToList(), cancellationToken);
        var born = await prestations.ForOrdersAsync(orders.Select(o => o.Id).ToList(), cancellationToken);
        return orders.Select(o =>
        {
            var isClient = o.ClientId == viewerId;
            var counterpart = isClient ? providerCards.GetValueOrDefault(o.ProviderId)?.BusinessName : clientCards.GetValueOrDefault(o.ClientId)?.DisplayName;
            var address = isClient || o.Status == OrderStatus.Acceptee ? o.Address : null;
            string? cancelledBy = o.CancelledBy is null ? null : o.CancelledBy == o.ClientId ? Roles.Client : Roles.Provider;
            return new OrderView(o.Id, o.Reference, o.OfferId, o.OfferTitle, o.Status, isClient ? Roles.Client : Roles.Provider, counterpart,
                o.Lines.Select(l => new OrderLineView(l.ItemId, l.Designation, l.Quantity, new Money(l.UnitPrice, o.Currency))).ToList(),
                o.Lines.Count == 0 ? null : new Money(o.LinesTotal, o.Currency), o.HandoverMode, address, o.LocationId,
                o.LocationId is { } l ? places.GetValueOrDefault(l) : null, o.DesiredStart, o.PlannedPaymentMode, o.Details, o.ExpiresAt,
                cancelledBy, o.Reason, born.TryGetValue(o.Id, out var p) ? p : null, o.Version, o.CreatedAt, o.ModifiedAt, o.ResumesPrestationId);
        }).ToList();
    }

    public async Task<OrderView> ViewAsync(Order order, Guid viewerId, CancellationToken cancellationToken) =>
        (await ViewAsync([order], viewerId, cancellationToken))[0];
}

/// <summary>The order machine (section 1): history line and notification for each transition, in the same unit of work.</summary>
public sealed class OrderMachine(IStatusHistory history, INotifier notifier, IUserDirectory users, IPlatformParameters parameters)
{
    public async Task AppliedAsync(Order order, (OrderStatus From, OrderStatus To)? transition, Guid? actorId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        await history.RecordAsync(TrackedObject.Commande, order.Id, transition?.From.ToString(), order.Status.ToString(), actorId, order.Reason, cancellationToken);
        var values = new Dictionary<string, string>
        {
            ["reference"] = order.Reference,
            ["title"] = order.OfferTitle,
            ["reason"] = order.Reason ?? "",
            ["hours"] = (await parameters.GetIntAsync(ParameterKeys.ProviderResponseHours, cancellationToken)).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        var messages = order.Status switch
        {
            OrderStatus.EnAttente => [(order.ProviderId, NotificationType.CommandeRecue, "order.received")],
            OrderStatus.Acceptee => [(order.ClientId, NotificationType.CommandeAcceptee, "order.accepted")],
            OrderStatus.Annulee when order.CancelledBy == order.ProviderId => [(order.ClientId, NotificationType.CommandeRefusee, "order.declined")],
            OrderStatus.Annulee => [(order.ProviderId, NotificationType.CommandeRefusee, "order.cancelled")],
            OrderStatus.Expiree => new[] { (order.ClientId, NotificationType.CommandeExpiree, "order.expired.client"), (order.ProviderId, NotificationType.CommandeExpiree, "order.expired.provider") },
            _ => Array.Empty<(Guid, NotificationType, string)>(),
        };
        var cards = await users.CardsAsync(messages.Select(m => m.Item1).ToList(), cancellationToken);
        foreach (var (recipient, type, template) in messages)
            notifier.Notify(recipient, cards.GetValueOrDefault(recipient)?.Language, type, template, values);
    }
}

public sealed record OrderItemInput(Guid? ItemId, int? Quantity);

public sealed record CreateOrderRequest(
    IReadOnlyList<OrderItemInput>? Items, HandoverMode? HandoverMode, string? Address, Guid? LocationId, DateTimeOffset? DesiredStart,
    PaymentMode? PlannedPaymentMode, string? Details, Guid? ResumesPrestationId = null);

public sealed class CreateOrderValidator : AbstractValidator<CreateOrderRequest>
{
    public CreateOrderValidator()
    {
        RuleFor(r => r.Address).MaximumLength(Order.MaxAddressLength);
        RuleFor(r => r.Details).MaximumLength(Order.MaxDetailsLength);
        RuleForEach(r => r.Items).ChildRules(i =>
        {
            i.RuleFor(x => x.ItemId).NotNull();
            i.RuleFor(x => x.Quantity).NotNull().InclusiveBetween(1, OrderLine.MaxQuantity);
        }).OverridePropertyName("items");
    }
}

/// <summary>
/// EP-051: POST /offers/{id}/orders. A signed-in client orders an offer « valable » (state machine, creation). An
/// Idempotency-Key is required. Prices are copied; the provider is notified and has delaiReponsePrestataire to answer.
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/offers")]
public sealed class CreateOrderEndpoint(
    IMatchingDb db, TimeProvider clock, ICurrentUser current, IOrderableOffers offers, IUserDirectory users, ILocationDirectory locations,
    IPlatformParameters parameters, OrderMachine machine, OrderViewer viewer, IPrestationDirectory prestations, IProviderDirectory providers) : ControllerBase
{
    public const string Sequence = "matching.order_number";

    [HttpPost("{id:guid}/orders")]
    [EnableRateLimiting(Policies.StrictRateLimit)]
    [Idempotent]
    public async Task<IActionResult> Post(Guid id, CreateOrderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var offer = await offers.FindAsync(id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (offer.ProviderId == current.Id)
            throw new DomainException("OWN_OFFER");
        if (!offer.Available)
            throw new DomainException("OFFER_NOT_AVAILABLE");

        var max = await parameters.GetIntAsync(ParameterKeys.MaxPendingOrdersPerClient, cancellationToken);
        if (await db.Orders.CountAsync(o => o.ClientId == current.Id && o.Status == OrderStatus.EnAttente, cancellationToken) >= max)
            throw new DomainException("TOO_MANY_PENDING_ORDERS");

        var lines = Lines(offer, request);
        if (request.HandoverMode is { } mode && (offer.Type != OfferType.Bien || !offer.HandoverModes.Contains(mode)))
            throw DomainException.Invalid("handoverMode", FieldCodes.NotAllowed);
        if (offer.Type == OfferType.Bien && request.HandoverMode is null)
            throw DomainException.Invalid("handoverMode", FieldCodes.Required);
        var needsAddress = offer.Type == OfferType.Service
            ? offer.Modality == Modality.ADomicile
            : request.HandoverMode is HandoverMode.LivraisonVendeur or HandoverMode.LivraisonPlateforme;
        if (needsAddress && (string.IsNullOrWhiteSpace(request.Address) || request.LocationId is null))
            throw new DomainException("ADDRESS_REQUIRED");
        if (request.LocationId is { } locationId)
        {
            var place = await locations.FindAsync(locationId, cancellationToken) ?? throw DomainException.Invalid("locationId");
            // No order crosses a border (D58, D92): neither the work nor the payment could follow.
            var seller = (await providers.CardsAsync([offer.ProviderId], cancellationToken)).GetValueOrDefault(offer.ProviderId);
            if (seller?.Point is { } home && home.CountryCode != place.CountryCode)
                throw DomainException.Invalid("locationId", FieldCodes.NotAllowed);
        }

        // D62: the planned mode defaults to the client's preferred one; it is shown to the provider before accepting.
        var paymentMode = request.PlannedPaymentMode
            ?? (await users.CardsAsync([current.Id], cancellationToken)).GetValueOrDefault(current.Id)?.PreferredPaymentMode
            ?? throw DomainException.Invalid("plannedPaymentMode", FieldCodes.Required);

        var hours = await parameters.GetIntAsync(ParameterKeys.ProviderResponseHours, cancellationToken);
        var reference = await References.NextAsync(db.Database, Sequence, "CMD", clock, cancellationToken);
        var order = new Order(clock, reference, offer.Id, offer.Title, current.Id, offer.ProviderId, offer.Currency, lines,
            new OrderChoices(request.HandoverMode, request.Address, request.LocationId, request.DesiredStart, paymentMode, request.Details),
            clock.GetUtcNow() + TimeSpan.FromHours(hours));
        if (request.ResumesPrestationId is { } resumed)
        {
            // D75: only a revoked prestation of this client with this provider can be resumed.
            var facts = await prestations.FindAsync(resumed, cancellationToken);
            if (facts is null || facts.ClientId != current.Id || facts.ProviderId != offer.ProviderId || facts.Status != nameof(PrestationStatus.Revoquee))
                throw DomainException.Invalid("resumesPrestationId");
            order.Resume(resumed);
        }

        db.Orders.Add(order);
        await machine.AppliedAsync(order, null, current.Id, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, await viewer.ViewAsync(order, current.Id, cancellationToken));
    }

    private static List<OrderLine> Lines(OrderableOffer offer, CreateOrderRequest request)
    {
        var items = request.Items ?? [];
        if (offer.Type == OfferType.Service)
        {
            if (items.Count > 0)
                throw DomainException.Invalid("items", FieldCodes.NotAllowed);
            return [];
        }

        if (items.Count == 0)
            throw DomainException.Invalid("items", FieldCodes.Required);
        if (items.Select(i => i.ItemId).Distinct().Count() != items.Count)
            throw DomainException.Invalid("items", FieldCodes.Duplicate);
        var lines = new List<OrderLine>();
        foreach (var input in items)
        {
            var item = offer.Items.SingleOrDefault(i => i.Id == input.ItemId) ?? throw DomainException.Invalid("items.itemId");
            if (!item.Available)
                throw new DomainException("ITEM_UNAVAILABLE");
            lines.Add(new OrderLine(item.Id, item.Designation, input.Quantity!.Value, item.Price));
        }

        return lines;
    }
}

/// <summary>EP-116: GET /orders?role=client|provider&amp;status=. EP-117: GET /orders/{id} (client or provider of the order, with an ETag).</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/orders")]
public sealed class ReadOrdersEndpoint(IMatchingDb db, ICurrentUser current, OrderViewer viewer) : ControllerBase
{
    [HttpGet]
    public async Task<CursorPage<OrderView>> List(string? role, OrderStatus? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var me = current.Id;
        var query = db.Orders.AsNoTracking().Include(o => o.Lines).AsQueryable();
        query = role switch
        {
            null or "" or Roles.Client => query.Where(o => o.ClientId == me),
            Roles.Provider => query.Where(o => o.ProviderId == me),
            _ => throw DomainException.Invalid("role"),
        };
        if (status is { } s)
            query = query.Where(o => o.Status == s);
        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var before))
                throw DomainException.Invalid("cursor");
            query = query.Where(o => o.Id.CompareTo(before) < 0);
        }

        var rows = await query.OrderByDescending(o => o.Id).Take(take + 1).ToListAsync(cancellationToken);
        var views = (await viewer.ViewAsync(rows, me, cancellationToken)).ToList();
        return CursorPage.From(views, take, v => v.Id.ToString());
    }

    [HttpGet("{id:guid}")]
    public async Task<OrderView> Get(Guid id, CancellationToken cancellationToken)
    {
        var order = await OrderAccess.ForPartyAsync(db, id, current.Id, cancellationToken, tracking: false);
        Response.Headers.ETag = Versions.ETag(order.Version);
        return await viewer.ViewAsync(order, current.Id, cancellationToken);
    }
}

public static class OrderAccess
{
    /// <summary>The order for its client or its provider; anyone else gets 404.</summary>
    public static async Task<Order> ForPartyAsync(IMatchingDb db, Guid id, Guid userId, CancellationToken cancellationToken, bool tracking = true)
    {
        var query = db.Orders.Include(o => o.Lines).AsQueryable();
        if (!tracking)
            query = query.AsNoTracking();
        var order = await query.SingleOrDefaultAsync(o => o.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (order.ClientId != userId && order.ProviderId != userId)
            throw new DomainException("NOT_FOUND");
        return order;
    }
}

public sealed record AcceptOrderRequest(MoneyInput? Price, MoneyInput? Deposit, string? Delay, DateTimeOffset? StartDate, string? Description,
    IReadOnlyList<QuoteLineInput>? Quote = null);

public sealed record MoneyInput(long? Amount, string? Currency);

public sealed class AcceptOrderValidator : AbstractValidator<AcceptOrderRequest>
{
    public AcceptOrderValidator()
    {
        RuleFor(r => r.Price).NotNull();
        RuleFor(r => r.Price!.Amount).NotNull().GreaterThanOrEqualTo(0).When(r => r.Price is not null).OverridePropertyName("price.amount");
        RuleFor(r => r.Description).NotEmpty().MaximumLength(FrozenTerms.MaxDescriptionLength);
        RuleFor(r => r.Delay).MaximumLength(FrozenTerms.MaxDelayLength);
    }
}

public sealed record DeclineOrderRequest(string? Reason);

/// <summary>
/// EP-052 accept (the provider sets the terms; a prestation EnAttenteDeValidation is born), EP-053 decline (with a
/// reason), EP-054 cancel (the client). If-Match is honoured.
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/orders")]
public sealed class OrderActionsEndpoint(
    IMatchingDb db, TimeProvider clock, ICurrentUser current, OrderMachine machine, OrderViewer viewer, IOrderableOffers offers,
    ICommissionGate commissions, ISlotBook slots, IPrestationOpener prestations, IPlatformParameters parameters) : ControllerBase
{
    [HttpPost("{id:guid}/accept")]
    public async Task<IActionResult> Accept(Guid id, AcceptOrderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var order = await OrderAccess.ForPartyAsync(db, id, current.Id, cancellationToken);
        Versions.Check(Request, order.Version);
        if (order.ProviderId == current.Id && order.Status == OrderStatus.EnAttente && await commissions.HasUnpaidDueCommissionAsync(current.Id, cancellationToken))
            throw new DomainException("COMMISSION_UNPAID");
        var transition = order.Accept(clock, current.Id);

        var price = Money(request.Price!, order.Currency, "price");
        long? deposit = request.Deposit is null ? null : Money(request.Deposit, order.Currency, "deposit").Amount;
        var startsAt = request.StartDate?.ToUniversalTime() ?? order.DesiredStart;
        if (request.StartDate is { } start && start <= clock.GetUtcNow())
            throw DomainException.Invalid("startDate", FieldCodes.OutOfRange);
        if (startsAt is { } s && await slots.IsTakenAsync(order.ProviderId, s, cancellationToken))
            throw new DomainException("SLOT_TAKEN");
        var offer = await offers.FindAsync(order.OfferId, cancellationToken) ?? throw new DomainException("OFFER_NOT_AVAILABLE");
        // D60: a ServNova delivery costs the flat fee of the zone (fraisLivraisonParVille); a seller's own delivery, the offer's fee.
        var deliveryFee = order.HandoverMode switch
        {
            HandoverMode.LivraisonPlateforme => await parameters.GetIntAsync(ParameterKeys.DeliveryFeePerCity, cancellationToken),
            HandoverMode.LivraisonVendeur => offer.DeliveryFee?.Amount,
            _ => (long?)null,
        };

        var prestationId = await prestations.OpenFromOrderAsync(new OrderAgreement(order.Id, order.ClientId, order.ProviderId, order.OfferTitle,
            request.Description!, price, deposit is > 0 ? deposit : null, string.IsNullOrWhiteSpace(request.Delay) ? null : request.Delay.Trim(),
            startsAt, offer.Modality, order.Address, order.HandoverMode, deliveryFee, order.LocationId,
            QuoteInputs.Lines(request.Quote, order.Currency)), current.Id, cancellationToken);
        await machine.AppliedAsync(order, transition, current.Id, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, await prestations.ViewAsync(prestationId, current.Id, cancellationToken));
    }

    [HttpPost("{id:guid}/decline")]
    public async Task<OrderView> Decline(Guid id, DeclineOrderRequest request, CancellationToken cancellationToken)
    {
        var order = await OrderAccess.ForPartyAsync(db, id, current.Id, cancellationToken);
        Versions.Check(Request, order.Version);
        var transition = order.Decline(clock, current.Id, request?.Reason);
        return await SaveAsync(order, transition, cancellationToken);
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<OrderView> Cancel(Guid id, CancellationToken cancellationToken)
    {
        var order = await OrderAccess.ForPartyAsync(db, id, current.Id, cancellationToken);
        Versions.Check(Request, order.Version);
        var transition = order.Cancel(clock, current.Id);
        return await SaveAsync(order, transition, cancellationToken);
    }

    private async Task<OrderView> SaveAsync(Order order, (OrderStatus, OrderStatus) transition, CancellationToken cancellationToken)
    {
        await machine.AppliedAsync(order, transition, current.Id, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        Response.Headers.ETag = Versions.ETag(order.Version);
        return await viewer.ViewAsync(order, current.Id, cancellationToken);
    }

    private static Money Money(MoneyInput input, string currency, string field)
    {
        if (input.Amount is not { } amount || amount < 0)
            throw DomainException.Invalid($"{field}.amount", FieldCodes.OutOfRange);
        if (input.Currency is { } c && !string.Equals(c, currency, StringComparison.Ordinal))
            throw DomainException.Invalid($"{field}.currency", FieldCodes.NotAllowed);
        return new Money(amount, currency);
    }
}

/// <summary>Scheduled task (section 7): an order without answer after delaiReponsePrestataire expires; both parties are told.</summary>
public sealed class ExpireOrdersTask(IMatchingDb db, TimeProvider clock, OrderMachine machine) : Platform.Scheduling.IScheduledTask
{
    public string Name => "orders.expiry";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var due = await db.Orders.Where(o => o.Status == OrderStatus.EnAttente && o.ExpiresAt <= now)
            .OrderBy(o => o.ExpiresAt).Take(200).ToListAsync(cancellationToken);
        foreach (var order in due)
            await machine.AppliedAsync(order, order.Expire(clock), null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return due.Count;
    }
}
