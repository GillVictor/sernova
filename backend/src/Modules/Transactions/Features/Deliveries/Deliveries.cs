using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Modules.Transactions.Domain;
using ServNova.Modules.Transactions.Features.Prestations;
using ServNova.Modules.Transactions.Infrastructure;
using ServNova.Platform;
using ServNova.Platform.Scheduling;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Transactions.Features.Deliveries;

/// <summary>
/// The handover code (D78): six digits derived from a server key (<c>Deliveries__CodeKey</c>, base64, 32 bytes at
/// least, required in Production) and the delivery's salt. Nothing of the code is stored; the client reads it
/// (EP-097), the courier types it (EP-103), the comparison takes constant time. Outside Production a random key is
/// drawn at each start: the client then reads the new code after a restart.
/// </summary>
public sealed class DeliveryCodes
{
    private readonly byte[] _key;

    public DeliveryCodes(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        var base64 = configuration["Deliveries:CodeKey"];
        if (string.IsNullOrWhiteSpace(base64))
        {
            if (environment.IsProduction())
                throw new InvalidOperationException("The secret Deliveries__CodeKey is required in Production (base64, 32 bytes at least).");
            _key = RandomNumberGenerator.GetBytes(32);
            return;
        }

        _key = Convert.FromBase64String(base64);
        if (_key.Length < 32)
            throw new InvalidOperationException("The secret Deliveries__CodeKey must hold at least 32 bytes (256 bits).");
    }

    public static byte[] NewSalt() => RandomNumberGenerator.GetBytes(Delivery.SaltLength);

    public string CodeOf(Delivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        var data = delivery.Id.ToByteArray().Concat(delivery.CodeSalt).ToArray();
        var mac = HMACSHA256.HashData(_key, data);
        var number = (BitConverter.ToUInt32(mac, 0) & 0x7FFFFFFF) % 1_000_000;
        return number.ToString("D6", CultureInfo.InvariantCulture);
    }

    public bool Matches(Delivery delivery, string? typed)
    {
        var clean = new string((typed ?? "").Where(char.IsDigit).ToArray());
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(CodeOf(delivery)), Encoding.ASCII.GetBytes(clean));
    }
}

/// <summary>Schema delivery (D78). <c>role</c>: client, provider or courier. The dropoff address goes to a courier only once they took it.</summary>
public sealed record DeliveryView(
    Guid Id, Guid PrestationId, string PrestationReference, string Title, DeliveryState Status, string Role, string PickupPoint, string? PickupLocation,
    string? DropoffPoint, string? DropoffLocation, Money Fee, DateTimeOffset ExpiresAt, string? CourierName, string? SellerName, int? CodeAttemptsLeft,
    DateTimeOffset? ClaimedAt, DateTimeOffset? PickedUpAt, DateTimeOffset? DeliveredAt, DateTimeOffset? ConfirmedAt, int Version, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record DeliveryCodeView(string Code);

public static class DeliveryRoles
{
    public const string Courier = "courier";
}

/// <summary>Builds the delivery views: names come from Accounts, never a phone number.</summary>
public sealed class DeliveryViewer(ITransactionsDb db, IUserDirectory users, IProviderDirectory providers, IPlatformParameters parameters)
{
    public async Task<DeliveryView> ViewAsync(Delivery d, Guid viewerId, CancellationToken cancellationToken) =>
        (await ViewAsync([d], viewerId, cancellationToken))[0];

    public async Task<IReadOnlyList<DeliveryView>> ViewAsync(IReadOnlyList<Delivery> deliveries, Guid viewerId, CancellationToken cancellationToken)
    {
        if (deliveries.Count == 0)
            return [];
        var ids = deliveries.Select(d => d.PrestationId).Distinct().ToList();
        var prestations = await db.Prestations.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);
        var labels = await users.LocationLabelsAsync(deliveries.SelectMany(d => new[] { d.PickupLocationId, d.DropoffLocationId }).Distinct().ToList(), cancellationToken);
        var couriers = await users.CardsAsync(deliveries.Select(d => d.CourierId).OfType<Guid>().Distinct().ToList(), cancellationToken);
        var sellers = await providers.CardsAsync(prestations.Values.Select(p => p.ProviderId).Distinct().ToList(), cancellationToken);
        var maxAttempts = await parameters.GetIntAsync(ParameterKeys.HandoverCodeAttempts, cancellationToken);
        return deliveries.Select(d =>
        {
            var p = prestations[d.PrestationId];
            var role = viewerId == p.ClientId ? Roles.Client : viewerId == p.ProviderId ? Roles.Provider : DeliveryRoles.Courier;
            var courier = role == DeliveryRoles.Courier;
            var showDropoff = !courier || d.CourierId == viewerId;
            return new DeliveryView(d.Id, d.PrestationId, p.Reference, p.Title, d.Status, role, d.PickupPoint, labels.GetValueOrDefault(d.PickupLocationId),
                showDropoff ? d.DropoffPoint : null, labels.GetValueOrDefault(d.DropoffLocationId), d.FeeAmount, d.ExpiresAt,
                courier ? null : d.CourierId is { } c ? couriers.GetValueOrDefault(c)?.DisplayName : null,
                sellers.GetValueOrDefault(p.ProviderId)?.BusinessName,
                courier && d.CourierId == viewerId ? Math.Max(0, maxAttempts - d.CodeAttempts) : null,
                d.ClaimedAt, d.PickedUpAt, d.DeliveredAt, d.ConfirmedAt, d.Version, d.CreatedAt, d.ModifiedAt);
        }).ToList();
    }
}

/// <summary>
/// The component of the delivery's state machine (section 6): history line (object Livraison), notifications, and
/// the delivery fee expected from the client by the courier once the handover is confirmed (D53).
/// </summary>
public sealed class DeliveryMachine(
    ITransactionsDb db, IStatusHistory history, INotifier notifier, IUserDirectory users, IPaymentPlanner payments, ICourierDirectory couriers,
    ILocationDirectory locations)
{
    public async Task AppliedAsync(Delivery delivery, Prestation prestation, DeliveryTransition transition, Guid? actorId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(prestation);
        ArgumentNullException.ThrowIfNull(transition);
        await history.RecordAsync(TrackedObject.Livraison, delivery.Id, transition.From?.ToString(), transition.To.ToString(), actorId, transition.Reason, cancellationToken);

        // Arrived or stopped: where the courier was is nobody's business any more (D90).
        if (!delivery.IsTrackable)
            await db.CourierPositions.Where(p => p.DeliveryId == delivery.Id).ExecuteDeleteAsync(cancellationToken);

        if (transition.To == DeliveryState.Confirmee && delivery.Fee > 0 && delivery.CourierId is { } courierId)
        {
            await payments.ExpectAsync(new PaymentExpectation(prestation.Id, prestation.Reference, prestation.ClientId, courierId,
                ExpectedPaymentKind.DeliveryFee, delivery.FeeAmount, prestation.Terms.CommissionRate), cancellationToken);
        }

        IReadOnlyList<Guid> recipients;
        string template;
        NotificationType type;
        switch (transition.To)
        {
            case DeliveryState.EnAttenteLivreur:
                // The couriers whose coverage contains the pickup locality (never the parties themselves).
                var pickup = await locations.FindAsync(delivery.PickupLocationId, cancellationToken);
                var covering = pickup is null ? [] : await couriers.CoveringAsync(pickup, cancellationToken);
                recipients = covering.Where(id => id != prestation.ClientId && id != prestation.ProviderId).ToList();
                (template, type) = ("delivery.available", NotificationType.LivraisonDisponible);
                break;
            case DeliveryState.PriseEnCharge:
                (recipients, template, type) = ([prestation.ClientId, prestation.ProviderId], "delivery.claimed", NotificationType.LivraisonPriseEnCharge);
                break;
            case DeliveryState.Ramassee:
                (recipients, template, type) = ([prestation.ClientId], "delivery.picked-up", NotificationType.LivraisonRamassee);
                break;
            case DeliveryState.Livree:
                (recipients, template, type) = ([prestation.ClientId], "delivery.arrived", NotificationType.LivraisonRamassee);
                break;
            case DeliveryState.Confirmee:
                (recipients, template, type) = ([prestation.ProviderId], "delivery.confirmed", NotificationType.LivraisonConfirmee);
                break;
            case DeliveryState.Expiree:
                (recipients, template, type) = ([prestation.ProviderId, prestation.ClientId], "delivery.expired", NotificationType.LivraisonExpiree);
                break;
            case DeliveryState.Annulee when delivery.CourierId is { } c:
                (recipients, template, type) = ([c], "delivery.cancelled", NotificationType.LivraisonAnnulee);
                break;
            default:
                return;
        }

        var cards = await users.CardsAsync(recipients, cancellationToken);
        var values = new Dictionary<string, string>
        {
            ["reference"] = prestation.Reference,
            ["title"] = prestation.Title,
            ["fee"] = Amounts.Format(delivery.FeeAmount),
            ["reason"] = transition.Reason ?? "",
        };
        foreach (var recipient in recipients)
        {
            // A courier is not a party: the notification names no prestation they could not open.
            var forParty = recipient == prestation.ClientId || recipient == prestation.ProviderId;
            notifier.Notify(recipient, cards.GetValueOrDefault(recipient)?.Language, type, template, values, forParty ? prestation.Id : null);
        }
    }
}

/// <summary>Formats an amount for a notification text ("1 500 FCFA").</summary>
public static class Amounts
{
    public static string Format(Money money)
    {
        var grouped = money.Amount.ToString("#,0", CultureInfo.InvariantCulture).Replace(",", "\u202F", StringComparison.Ordinal);
        var unit = money.Currency is "XAF" or "XOF" ? "FCFA" : money.Currency;
        return $"{grouped}\u00A0{unit}";
    }
}

/// <summary>Implements <see cref="IDeliveryGate"/>: the guard of « Terminee » for a sale delivered by ServNova.</summary>
public sealed class DeliveryGate(ITransactionsDb db) : IDeliveryGate
{
    public Task<bool> IsDeliveryConfirmedAsync(Guid prestationId, CancellationToken cancellationToken = default) =>
        db.Deliveries.AnyAsync(d => d.PrestationId == prestationId && d.Status == DeliveryState.Confirmee, cancellationToken);
}

/// <summary>Only an active courier works on deliveries (D61).</summary>
public sealed class CourierAccess(ICurrentUser current, ICourierDirectory couriers)
{
    public async Task<CourierCard> ActiveAsync(CancellationToken cancellationToken)
    {
        var card = await couriers.FindAsync(current.Id, cancellationToken);
        return card is { Status: ProfileStatus.Actif } ? card : throw new DomainException("FORBIDDEN");
    }
}

public sealed record ReadyRequest(string? PickupNote);

public sealed class ReadyRequestValidator : AbstractValidator<ReadyRequest>
{
    public ReadyRequestValidator() => RuleFor(r => r.PickupNote).MaximumLength(Delivery.MaxPointLength);
}

/// <summary>EP-097 and EP-098: the delivery of a sale, from the prestation.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/prestations")]
public sealed class PrestationDeliveryEndpoint(
    ITransactionsDb db, TimeProvider clock, ICurrentUser current, DeliveryMachine machine, DeliveryViewer viewer, DeliveryCodes codes,
    IProviderDirectory providers, IPlatformParameters parameters) : ControllerBase
{
    /// <summary>EP-097: the client reads the handover code, to give it to the courier at the door (never shown to the courier).</summary>
    [HttpGet("{id:guid}/delivery-code")]
    public async Task<DeliveryCodeView> Code(Guid id, CancellationToken cancellationToken)
    {
        var (prestation, party) = await PrestationAccess.ForPartyAsync(db, id, current.Id, cancellationToken);
        if (party != Party.Client)
            throw new DomainException("FORBIDDEN");
        var delivery = await db.Deliveries.AsNoTracking().SingleOrDefaultAsync(d => d.PrestationId == prestation.Id, cancellationToken)
            ?? throw new DomainException("NOT_A_DELIVERY");
        return new DeliveryCodeView(codes.CodeOf(delivery));
    }

    /// <summary>
    /// EP-098: the seller declares the article ready; the delivery is published to the couriers whose coverage contains
    /// the pickup locality (the seller's place). Again after an expiry, it is published once more.
    /// </summary>
    [HttpPost("{id:guid}/ready")]
    public async Task<IActionResult> Ready(Guid id, ReadyRequest? request, CancellationToken cancellationToken)
    {
        var (prestation, party) = await PrestationAccess.ForPartyAsync(db, id, current.Id, cancellationToken);
        if (party != Party.Provider)
            throw new DomainException("FORBIDDEN");
        if (prestation.Terms.HandoverMode is null)
            throw new DomainException("NOT_A_SALE");
        if (prestation.Terms.HandoverMode != HandoverMode.LivraisonPlateforme)
            throw new DomainException("HANDOVER_IS_PICKUP");
        if (prestation.Status != PrestationStatus.EnCours)
            throw new DomainException("INVALID_TRANSITION");

        var seller = (await providers.CardsAsync([prestation.ProviderId], cancellationToken)).GetValueOrDefault(prestation.ProviderId);
        var pickupLocation = seller?.Point?.Id ?? throw new DomainException("LOCATION_REQUIRED");
        var dropoffLocation = prestation.Terms.PlaceLocationId ?? throw new DomainException("LOCATION_REQUIRED");
        var note = string.IsNullOrWhiteSpace(request?.PickupNote) ? null : request.PickupNote.Trim();
        var pickupPoint = note ?? seller.BusinessName;
        var expiresAt = clock.GetUtcNow() + TimeSpan.FromHours(await parameters.GetIntAsync(ParameterKeys.DeliveryWithoutCourierHours, cancellationToken));

        var delivery = await db.Deliveries.SingleOrDefaultAsync(d => d.PrestationId == prestation.Id, cancellationToken);
        DeliveryTransition transition;
        if (delivery is null)
        {
            delivery = new Delivery(clock, prestation.Id, pickupPoint, pickupLocation, prestation.Terms.Place ?? "", dropoffLocation,
                prestation.Terms.DeliveryFee ?? 0, prestation.Terms.Currency, expiresAt, DeliveryCodes.NewSalt());
            db.Deliveries.Add(delivery);
            transition = new DeliveryTransition(null, DeliveryState.EnAttenteLivreur);
        }
        else
        {
            transition = delivery.Republish(clock, pickupPoint, expiresAt);
        }

        await machine.AppliedAsync(delivery, prestation, transition, current.Id, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, await viewer.ViewAsync(delivery, current.Id, cancellationToken));
    }
}

public sealed record ConfirmDeliveryRequest(string? Code);

/// <summary>EP-099 to EP-103 and EP-128: the courier's side (an active courier profile is required, D61).</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/deliveries")]
public sealed class DeliveriesEndpoint(
    ITransactionsDb db, TimeProvider clock, CourierAccess access, DeliveryMachine machine, DeliveryViewer viewer,
    DeliveryCodes codes, ICommissionGate commissions, IPlatformParameters parameters, ILocationDirectory locations) : ControllerBase
{
    /// <summary>Deliveries read at most per page of EP-099 (V1 scale, as the search, D70).</summary>
    private const int MaxCandidates = 500;

    /// <summary>EP-099: the deliveries waiting for a courier whose pickup locality the caller's coverage contains.</summary>
    [HttpGet("available")]
    public async Task<CursorPage<DeliveryView>> Available(int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var me = await access.ActiveAsync(cancellationToken);
        var take = PageRequest.NormalizeLimit(limit);
        var offset = Offset(cursor);
        var now = clock.GetUtcNow();
        var candidates = await db.Deliveries.AsNoTracking()
            .Where(d => d.Status == DeliveryState.EnAttenteLivreur && d.ExpiresAt > now)
            .OrderBy(d => d.ExpiresAt).ThenBy(d => d.Id).Take(MaxCandidates).ToListAsync(cancellationToken);
        var parties = await db.Prestations.AsNoTracking().Where(p => candidates.Select(c => c.PrestationId).Contains(p.Id))
            .Select(p => new { p.Id, p.ClientId, p.ProviderId }).ToDictionaryAsync(p => p.Id, cancellationToken);
        var points = new Dictionary<Guid, LocationPoint?>();
        foreach (var l in candidates.Select(c => c.PickupLocationId).Distinct())
            points[l] = await locations.FindAsync(l, cancellationToken);
        var visible = candidates.Where(d =>
                parties[d.PrestationId].ClientId != me.Id && parties[d.PrestationId].ProviderId != me.Id
                && points[d.PickupLocationId] is { } place && CoverageRule.Covers(me.Point, me.CoverageMode, me.RadiusKm, place))
            .ToList();
        var page = visible.Skip(offset).Take(take + 1).ToList();
        var views = await viewer.ViewAsync(page.Take(take).ToList(), me.Id, cancellationToken);
        return new CursorPage<DeliveryView>(views, page.Count > take ? Cursor.Encode((offset + take).ToString(CultureInfo.InvariantCulture)) : null);
    }

    /// <summary>EP-128: the deliveries the caller took, the running ones first.</summary>
    [HttpGet("mine")]
    public async Task<CursorPage<DeliveryView>> Mine(DeliveryState? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var me = await access.ActiveAsync(cancellationToken);
        var take = PageRequest.NormalizeLimit(limit);
        var offset = Offset(cursor);
        var query = db.Deliveries.AsNoTracking().Where(d => d.CourierId == me.Id);
        if (status is { } s)
            query = query.Where(d => d.Status == s);
        var rows = await query.OrderBy(d => d.Status == DeliveryState.Confirmee || d.Status == DeliveryState.Annulee)
            .ThenByDescending(d => d.ClaimedAt).ThenBy(d => d.Id).Skip(offset).Take(take + 1).ToListAsync(cancellationToken);
        var views = await viewer.ViewAsync(rows.Take(take).ToList(), me.Id, cancellationToken);
        return new CursorPage<DeliveryView>(views, rows.Count > take ? Cursor.Encode((offset + take).ToString(CultureInfo.InvariantCulture)) : null);
    }

    /// <summary>EP-100: the first courier who accepts takes it; the others get ALREADY_CLAIMED (version of the delivery).</summary>
    [HttpPost("{id:guid}/claim")]
    [EnableRateLimiting(Policies.StrictRateLimit)]
    public async Task<DeliveryView> Claim(Guid id, CancellationToken cancellationToken)
    {
        var me = await access.ActiveAsync(cancellationToken);
        var delivery = await db.Deliveries.SingleOrDefaultAsync(d => d.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        var prestation = await db.Prestations.SingleAsync(p => p.Id == delivery.PrestationId, cancellationToken);
        if (prestation.ClientId == me.Id || prestation.ProviderId == me.Id)
            throw new DomainException("FORBIDDEN");
        var place = await locations.FindAsync(delivery.PickupLocationId, cancellationToken);
        if (delivery.Status == DeliveryState.EnAttenteLivreur && (place is null || !CoverageRule.Covers(me.Point, me.CoverageMode, me.RadiusKm, place)))
            throw new DomainException("FORBIDDEN");
        if (await commissions.HasUnpaidDueCommissionAsync(me.Id, cancellationToken))
            throw new DomainException("COMMISSION_UNPAID");
        var transition = delivery.Claim(clock, me.Id);
        await machine.AppliedAsync(delivery, prestation, transition, me.Id, cancellationToken);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainException("ALREADY_CLAIMED");
        }

        return await viewer.ViewAsync(delivery, me.Id, cancellationToken);
    }

    /// <summary>EP-101: the courier picked the article up; the client is told.</summary>
    [HttpPost("{id:guid}/pickup")]
    public Task<DeliveryView> PickUp(Guid id, CancellationToken cancellationToken) =>
        ApplyAsync(id, (d, me) => Task.FromResult(d.PickUp(clock, me)), cancellationToken);

    /// <summary>EP-102: the courier is at the client's place; the client is asked for the code.</summary>
    [HttpPost("{id:guid}/deliver")]
    public Task<DeliveryView> Deliver(Guid id, CancellationToken cancellationToken) =>
        ApplyAsync(id, (d, me) => Task.FromResult(d.Deliver(clock, me)), cancellationToken);

    /// <summary>
    /// EP-103: the courier types the client's code (limited attempts, essaisCodeRemise). Confirmed, the sale can be
    /// completed and the delivery fee is expected from the client by the courier.
    /// </summary>
    [HttpPost("{id:guid}/confirm")]
    [EnableRateLimiting(Policies.StrictRateLimit)]
    public async Task<DeliveryView> Confirm(Guid id, ConfirmDeliveryRequest request, CancellationToken cancellationToken)
    {
        var max = await parameters.GetIntAsync(ParameterKeys.HandoverCodeAttempts, cancellationToken);
        return await ApplyAsync(id, async (d, me) =>
        {
            try
            {
                return d.Confirm(clock, me, codes.Matches(d, request?.Code), max);
            }
            catch (DomainException e) when (e.Code is "INVALID_CODE" or "CODE_LOCKED")
            {
                await db.SaveChangesAsync(cancellationToken); // keep the attempt count
                throw;
            }
        }, cancellationToken);
    }

    private async Task<DeliveryView> ApplyAsync(Guid id, Func<Delivery, Guid, Task<DeliveryTransition>> move, CancellationToken cancellationToken)
    {
        var me = await access.ActiveAsync(cancellationToken);
        var delivery = await db.Deliveries.SingleOrDefaultAsync(d => d.Id == id && d.CourierId == me.Id, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        var prestation = await db.Prestations.SingleAsync(p => p.Id == delivery.PrestationId, cancellationToken);
        var transition = await move(delivery, me.Id);
        await machine.AppliedAsync(delivery, prestation, transition, me.Id, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return await viewer.ViewAsync(delivery, me.Id, cancellationToken);
    }

    private static int Offset(string? cursor)
    {
        if (cursor is null)
            return 0;
        return Cursor.TryDecode(cursor, out var payload) && int.TryParse(payload, NumberStyles.None, CultureInfo.InvariantCulture, out var o)
            ? o
            : throw DomainException.Invalid("cursor");
    }
}

/// <summary>Scheduled task (section 7): a delivery nobody took within delaiLivraisonSansPreneur expires; seller and client are told.</summary>
public sealed class ExpireDeliveriesTask(ITransactionsDb db, TimeProvider clock, DeliveryMachine machine) : IScheduledTask
{
    public string Name => "deliveries.expiration";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var due = await db.Deliveries.Where(d => d.Status == DeliveryState.EnAttenteLivreur && d.ExpiresAt <= now).Take(200).ToListAsync(cancellationToken);
        foreach (var delivery in due)
        {
            var prestation = await db.Prestations.SingleAsync(p => p.Id == delivery.PrestationId, cancellationToken);
            if (delivery.Expire(clock) is { } transition)
                await machine.AppliedAsync(delivery, prestation, transition, null, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return due.Count;
    }
}
