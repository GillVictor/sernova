using ServNova.SharedKernel;

namespace ServNova.Modules.Transactions.Domain;

/// <summary>
/// PositionLivreur (dictionary, technical table; D90): the last known place of the courier during a delivery. Each
/// sending replaces the row, so no track exists; it is erased at the arrival, at a cancellation, when the courier
/// stops sharing, and after <c>conservationPositionLivreur</c>.
/// </summary>
public sealed class CourierPosition
{
    /// <summary>A phone that says it is unsure by more than this gives no useful accuracy: the value is capped.</summary>
    public const int MaxAccuracyMeters = 100_000;

    private CourierPosition()
    {
    }

    public CourierPosition(Guid deliveryId, double? latitude, double? longitude, double? accuracyMeters, DateTimeOffset receivedAt)
    {
        DeliveryId = deliveryId;
        Latitude = Degrees(latitude, 90, "lat");
        Longitude = Degrees(longitude, 180, "lng");
        if (accuracyMeters is { } a)
        {
            if (!double.IsFinite(a) || a < 0)
                throw DomainException.Invalid("accuracy", FieldCodes.OutOfRange);
            AccuracyMeters = (int)Math.Min(Math.Ceiling(a), MaxAccuracyMeters);
        }

        ReceivedAt = receivedAt;
    }

    public Guid DeliveryId { get; private set; }

    public double Latitude { get; private set; }

    public double Longitude { get; private set; }

    public int? AccuracyMeters { get; private set; }

    /// <summary>Server clock: the age shown to the client does not depend on the courier's phone.</summary>
    public DateTimeOffset ReceivedAt { get; private set; }

    private static double Degrees(double? value, double max, string field)
    {
        if (value is not { } v)
            throw DomainException.Invalid(field, FieldCodes.Required);
        if (!double.IsFinite(v) || Math.Abs(v) > max)
            throw DomainException.Invalid(field, FieldCodes.OutOfRange);
        return v;
    }
}
