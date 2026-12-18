using ServNova.SharedKernel;

namespace ServNova.Modules.Catalog.Domain;

#pragma warning disable CA1707
/// <summary>EtatCreneau (dictionary).</summary>
public enum SlotState { Libre, Reserve }
#pragma warning restore CA1707

/// <summary>
/// Creneau (dictionary): an availability of a provider, attached to the profile so that two offers can never
/// book the same time. Slots of one provider never overlap (checked under a lock when added).
/// </summary>
public sealed class Slot : Entity
{
    public static readonly TimeSpan MaxLength = TimeSpan.FromHours(24);

    private Slot()
    {
    }

    public Slot(TimeProvider clock, Guid providerId, DateTimeOffset start, DateTimeOffset end)
        : base(clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        start = start.ToUniversalTime();
        end = end.ToUniversalTime();
        if (end <= start || end - start > MaxLength)
            throw DomainException.Invalid("end", FieldCodes.OutOfRange);
        if (start <= clock.GetUtcNow())
            throw DomainException.Invalid("start", FieldCodes.OutOfRange);
        ProviderId = providerId;
        Start = start;
        End = end;
        State = SlotState.Libre;
    }

    public Guid ProviderId { get; private set; }

    public DateTimeOffset Start { get; private set; }

    public DateTimeOffset End { get; private set; }

    public SlotState State { get; private set; }

    public bool Overlaps(DateTimeOffset start, DateTimeOffset end) => Start < end && start < End;

    public bool Contains(DateTimeOffset instant) => Start <= instant && instant < End;

    /// <summary>Libre to Reserve, when a prestation is scheduled on it; a reserved slot answers SLOT_TAKEN.</summary>
    public void Reserve(TimeProvider clock)
    {
        if (State == SlotState.Reserve)
            throw new DomainException("SLOT_TAKEN");
        State = SlotState.Reserve;
        Touch(clock);
    }

    /// <summary>Back to Libre when its prestation is revoked.</summary>
    public void Release(TimeProvider clock)
    {
        State = SlotState.Libre;
        Touch(clock);
    }
}
