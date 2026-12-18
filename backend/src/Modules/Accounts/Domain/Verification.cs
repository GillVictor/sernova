using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>Verification (dictionary): a provider's request to raise the verification level, with a proof file.</summary>
public sealed class Verification : Entity
{
    public const int MaxReasonLength = 200;

    private Verification()
    {
    }

    public Verification(TimeProvider clock, Guid providerId, VerificationType type, Guid fileId)
        : base(clock)
    {
        ProviderId = providerId;
        Type = type;
        FileId = fileId;
        Status = ValidationState.EnAttente;
    }

    public Guid ProviderId { get; private set; }

    public VerificationType Type { get; private set; }

    public Guid FileId { get; private set; }

    public ValidationState Status { get; private set; }

    public string? RejectionReason { get; private set; }

    public Guid? DecidedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>The level a validated verification of this type gives.</summary>
    public VerificationLevel GrantedLevel => Type switch
    {
        VerificationType.Identite => VerificationLevel.N2,
        VerificationType.Activite => VerificationLevel.N3,
        _ => VerificationLevel.N1,
    };

    public void Approve(TimeProvider clock, Guid adminId) => Decide(clock, adminId, ValidationState.Validee, null);

    public void Reject(TimeProvider clock, Guid adminId, string reason) => Decide(clock, adminId, ValidationState.Rejetee, reason);

    private void Decide(TimeProvider clock, Guid adminId, ValidationState state, string? reason)
    {
        if (Status != ValidationState.EnAttente)
            throw new DomainException("VERIFICATION_NOT_PENDING");
        Status = state;
        RejectionReason = reason;
        DecidedBy = adminId;
        DecidedAt = clock.GetUtcNow();
        Touch(clock);
    }
}
