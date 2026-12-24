using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Transactions.Domain;
using ServNova.Modules.Transactions.Features.Prestations;
using ServNova.Modules.Transactions.Infrastructure;
using ServNova.Platform;
using ServNova.Platform.Scheduling;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Transactions.Features.Deliveries;

public sealed record PositionRequest(double? Lat, double? Lng, double? Accuracy);

/// <summary>When the courier's phone sends the next position (parameter intervallePositionLivreur).</summary>
public sealed record PositionReceipt(int RefreshSeconds);

/// <summary><c>AgeSeconds</c> spares the reader a comparison with a phone clock that may be wrong.</summary>
public sealed record TrackedPosition(double Lat, double Lng, int? Accuracy, DateTimeOffset RecordedAt, int AgeSeconds);

/// <summary>The point of a locality (quartier or city), never an address (D80, D90).</summary>
public sealed record TrackedPlace(string? Label, double Lat, double Lng);

/// <summary>Schema courierTracking (D90).</summary>
public sealed record CourierTracking(
    Guid DeliveryId, DeliveryState Status, bool Visible, string? CourierName, TrackedPosition? Position, TrackedPlace? Pickup, TrackedPlace? Dropoff,
    int RefreshSeconds);

/// <summary>EP-132 and EP-133: the courier shares a position during their own delivery, by choice, and stops when they want (D90).</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/deliveries/{id:guid}/position")]
public sealed class CourierPositionEndpoint(ITransactionsDb db, TimeProvider clock, CourierAccess access, IPlatformParameters parameters) : ControllerBase
{
    [HttpPut]
    public async Task<PositionReceipt> Share(Guid id, PositionRequest request, CancellationToken cancellationToken)
    {
        var delivery = await OwnAsync(id, cancellationToken);
        if (!delivery.IsTrackable)
            throw new DomainException("INVALID_TRANSITION");
        var p = new CourierPosition(id, request?.Lat, request?.Lng, request?.Accuracy, clock.GetUtcNow());
        // One statement: two sendings that cross never conflict. Nothing is written if the delivery moved
        // meanwhile. A position that still crosses the arrival is never shown (EP-134) and the next step or the task erases it.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO transactions.courier_positions (delivery_id, latitude, longitude, accuracy_meters, received_at)
            SELECT d.id, {p.Latitude}, {p.Longitude}, {p.AccuracyMeters}, {p.ReceivedAt}
            FROM transactions.deliveries d
            WHERE d.id = {id} AND d.version = {delivery.Version}
            FOR SHARE
            ON CONFLICT (delivery_id) DO UPDATE SET latitude = excluded.latitude, longitude = excluded.longitude,
                accuracy_meters = excluded.accuracy_meters, received_at = excluded.received_at
            """, cancellationToken);
        return new PositionReceipt(await parameters.GetIntAsync(ParameterKeys.CourierPositionIntervalSeconds, cancellationToken));
    }

    [HttpDelete]
    public async Task<IActionResult> Stop(Guid id, CancellationToken cancellationToken)
    {
        await OwnAsync(id, cancellationToken);
        await db.CourierPositions.Where(p => p.DeliveryId == id).ExecuteDeleteAsync(cancellationToken);
        return NoContent();
    }

    private async Task<Delivery> OwnAsync(Guid id, CancellationToken cancellationToken)
    {
        var me = await access.ActiveAsync(cancellationToken);
        return await db.Deliveries.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id && d.CourierId == me.Id, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
    }
}

/// <summary>EP-134: a party of the sale follows the courier.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/prestations/{id:guid}/delivery/position")]
public sealed class CourierTrackingEndpoint(
    ITransactionsDb db, TimeProvider clock, ICurrentUser current, IUserDirectory users, ILocationDirectory locations, IPlatformParameters parameters)
    : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<CourierTracking> Track(Guid id, CancellationToken cancellationToken)
    {
        var (prestation, party) = await PrestationAccess.ForPartyAsync(db, id, current.Id, cancellationToken);
        var delivery = await db.Deliveries.AsNoTracking().SingleOrDefaultAsync(d => d.PrestationId == prestation.Id, cancellationToken)
            ?? throw new DomainException("NOT_A_DELIVERY");
        // After the pickup the way leads to the client's home: the seller stops seeing the courier (D90 b).
        var visible = party == Party.Client ? delivery.IsTrackable : delivery.Status == DeliveryState.PriseEnCharge;
        CourierPosition? position = null;
        if (visible)
        {
            var oldest = clock.GetUtcNow() - TimeSpan.FromMinutes(await parameters.GetIntAsync(ParameterKeys.CourierPositionRetentionMinutes, cancellationToken));
            position = await db.CourierPositions.AsNoTracking().SingleOrDefaultAsync(p => p.DeliveryId == delivery.Id && p.ReceivedAt > oldest, cancellationToken);
        }

        var labels = await users.LocationLabelsAsync(new[] { delivery.PickupLocationId, delivery.DropoffLocationId }.Distinct().ToList(), cancellationToken);
        var courier = delivery.CourierId is { } c ? (await users.CardsAsync([c], cancellationToken)).GetValueOrDefault(c) : null;
        return new CourierTracking(delivery.Id, delivery.Status, visible, courier?.DisplayName,
            position is null ? null : new TrackedPosition(position.Latitude, position.Longitude, position.AccuracyMeters, position.ReceivedAt,
                (int)Math.Max(0, (clock.GetUtcNow() - position.ReceivedAt).TotalSeconds)),
            await PlaceAsync(delivery.PickupLocationId), await PlaceAsync(delivery.DropoffLocationId),
            await parameters.GetIntAsync(ParameterKeys.CourierPositionIntervalSeconds, cancellationToken));

        async Task<TrackedPlace?> PlaceAsync(Guid locationId) =>
            await locations.FindAsync(locationId, cancellationToken) is { } l ? new TrackedPlace(labels.GetValueOrDefault(locationId), l.Latitude, l.Longitude) : null;
    }
}

/// <summary>Scheduled task (section 7): erases the positions older than conservationPositionLivreur (a phone switched off on the way, D90).</summary>
public sealed class PurgeCourierPositionsTask(ITransactionsDb db, TimeProvider clock, IPlatformParameters parameters) : IScheduledTask
{
    public string Name => "deliveries.positions";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var oldest = clock.GetUtcNow() - TimeSpan.FromMinutes(await parameters.GetIntAsync(ParameterKeys.CourierPositionRetentionMinutes, cancellationToken));
        return await db.CourierPositions.Where(p => p.ReceivedAt <= oldest).ExecuteDeleteAsync(cancellationToken);
    }
}
