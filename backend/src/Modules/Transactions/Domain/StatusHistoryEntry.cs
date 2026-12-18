using ServNova.SharedKernel;

namespace ServNova.Modules.Transactions.Domain;

/// <summary>
/// HistoriqueStatut (dictionary): one line per accepted transition, of an order, a prestation, a payment or a
/// delivery. Append only (AGENTS.md): never changed nor removed, which a database trigger enforces.
/// </summary>
public sealed class StatusHistoryEntry : Entity
{
    public const int MaxStatusLength = 30;
    public const int MaxReasonLength = 300;

    private StatusHistoryEntry()
    {
    }

    public StatusHistoryEntry(TimeProvider clock, TrackedObject objectType, Guid objectId, int sequence, string? from, string to, Guid? actorId, string? reason)
        : base(clock)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(to);
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        Sequence = sequence;
        ObjectType = objectType;
        ObjectId = objectId;
        From = from;
        To = to;
        ActorId = actorId;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    public TrackedObject ObjectType { get; private set; }

    public Guid ObjectId { get; private set; }

    /// <summary>Rank of the line among the object's lines (1 for its creation). Unique per object.</summary>
    public int Sequence { get; private set; }

    public string? From { get; private set; }

    public string To { get; private set; } = null!;

    /// <summary>Null for the platform (a scheduled task).</summary>
    public Guid? ActorId { get; private set; }

    public string? Reason { get; private set; }

    /// <summary>When it happened (the dictionary's « date »).</summary>
    public DateTimeOffset At => CreatedAt;
}
