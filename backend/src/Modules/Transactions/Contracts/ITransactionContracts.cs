using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Transactions.Domain;
using ServNova.SharedKernel;

namespace ServNova.Modules.Transactions.Contracts;

/// <summary>
/// The status history (dictionary « HistoriqueStatut »), open to the modules that own a tracked object (orders in
/// Matching, payments in Payments). Like the action log, a line joins the caller's unit of work.
/// </summary>
public interface IStatusHistory
{
    /// <summary>Adds the next line of the object (numbered 1, 2, 3... so that the order never depends on the clock).</summary>
    Task RecordAsync(TrackedObject objectType, Guid objectId, string? previousStatus, string newStatus, Guid? actorId, string? reason = null,
        CancellationToken cancellationToken = default);
}

/// <summary>What a provider agreed when accepting an order (EP-052): the terms to freeze.</summary>
public sealed record OrderAgreement(
    Guid OrderId,
    Guid ClientId,
    Guid ProviderId,
    string Title,
    string Description,
    Money Price,
    long? Deposit,
    string? Delay,
    DateTimeOffset? StartsAt,
    Modality Modality,
    string? Place,
    HandoverMode? HandoverMode,
    long? DeliveryFee,
    Guid? PlaceLocationId = null,
    IReadOnlyList<QuoteLine>? Quote = null);

/// <summary>What the client selected in voie B (EP-050): the proposal's terms, frozen as they are.</summary>
public sealed record ProposalAgreement(
    Guid ProposalId,
    Guid ClientId,
    Guid ProviderId,
    string Title,
    string Description,
    Money Price,
    long? Deposit,
    string? Delay,
    DateTimeOffset? StartsAt,
    Modality Modality,
    string? Place,
    IReadOnlyList<QuoteLine>? Quote = null);

/// <summary>
/// Told when a prestation of voie B is revoked before it started (state machine, section 2): the request it came
/// from may reopen. Implemented by Matching; nothing happens without it.
/// </summary>
public interface IProposalOrigin
{
    Task RevokedBeforeStartAsync(Guid proposalId, CancellationToken cancellationToken = default);
}

/// <summary>Births of prestations, for the modules that agree on one (voie A: an accepted order; voie B: a selected proposal).</summary>
public interface IPrestationOpener
{
    /// <summary>Adds the prestation (EnAttenteDeValidation) and its first history line to the unit of work; returns its id.</summary>
    Task<Guid> OpenFromOrderAsync(OrderAgreement agreement, Guid acceptedBy, CancellationToken cancellationToken = default);

    /// <summary>
    /// Voie B: adds the prestation, scheduled at once, with its history line, its slot (SLOT_TAKEN if the start falls
    /// in a taken slot) and its expected deposit, to the unit of work; returns its id.
    /// </summary>
    Task<Guid> OpenFromProposalAsync(ProposalAgreement agreement, Guid selectedBy, CancellationToken cancellationToken = default);

    /// <summary>The prestation born from each proposal, if any.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> ForProposalsAsync(IReadOnlyCollection<Guid> proposalIds, CancellationToken cancellationToken = default);

    /// <summary>The prestation as <paramref name="viewerId"/> sees it (schema prestation), once saved.</summary>
    Task<object> ViewAsync(Guid prestationId, Guid viewerId, CancellationToken cancellationToken = default);

    /// <summary>The prestation born from each order, if any.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> ForOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default);
}

/// <summary>
/// D54: a beneficiary with an unpaid commission that is due may not accept an order, send a proposal or take a
/// delivery. Implemented by the Payments module (lot 4); until then no commission exists.
/// </summary>
public interface ICommissionGate
{
    Task<bool> HasUnpaidDueCommissionAsync(Guid beneficiaryId, CancellationToken cancellationToken = default);
}

/// <summary>Guard of « EnCours »: the agreed deposit is confirmed (Payments, lot 4).</summary>
public interface IDepositGate
{
    Task<bool> IsDepositConfirmedAsync(Guid prestationId, CancellationToken cancellationToken = default);
}

/// <summary>Guard of « Terminee » for a sale delivered by ServNova: the delivery is confirmed (lot 7).</summary>
public interface IDeliveryGate
{
    Task<bool> IsDeliveryConfirmedAsync(Guid prestationId, CancellationToken cancellationToken = default);
}

/// <summary>What the Payments module may know of a prestation: its parties and how it is named, never the terms' text.</summary>
public sealed record PrestationFacts(Guid Id, string Reference, string Title, Guid ClientId, Guid ProviderId, string Status, DateTimeOffset UpdatedAt = default);

/// <summary>
/// The closing transitions that the Payments module drives (lot 5, D76): opening a dispute and deciding it. Each
/// call checks the state machine, writes the history and notifies, in the caller's unit of work.
/// </summary>
public interface IPrestationClosure
{
    /// <summary>To Contestee (EP-070). The actor must be a party (NOT_FOUND otherwise). Returns the facts after the move.</summary>
    Task<PrestationFacts> OpenDisputeAsync(Guid prestationId, Guid actorId, string reason, CancellationToken cancellationToken = default);

    /// <summary>Contestee to Validee, or to Revoquee when <paramref name="revoke"/> (EP-077).</summary>
    Task DecideAsync(Guid prestationId, Guid adminId, bool revoke, string reason, CancellationToken cancellationToken = default);
}

/// <summary>What the prestation view shows of its closing (dispute, reviews), for the viewer. Payments (lot 5).</summary>
public interface IClosureLedger
{
    Task<(object? Dispute, object? Review)> ForPrestationAsync(Guid prestationId, Guid viewerId, CancellationToken cancellationToken = default);
}

public interface IPrestationDirectory
{
    Task<PrestationFacts?> FindAsync(Guid prestationId, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, PrestationFacts>> FindManyAsync(IReadOnlyCollection<Guid> prestationIds, CancellationToken cancellationToken = default);
}

/// <summary>What a payment settles (NaturePaiement): a part of the price, the delivery, or an accepted supplementary quote (D91).</summary>
public enum ExpectedPaymentKind { Deposit, Balance, DeliveryFee, Supplement }

/// <summary>
/// A payment the client owes to a beneficiary, from the frozen terms (state machine, section 4) or from the
/// supplementary quote <c>QuoteId</c> that the client accepted.
/// </summary>
public sealed record PaymentExpectation(
    Guid PrestationId, string Reference, Guid ClientId, Guid BeneficiaryId, ExpectedPaymentKind Kind, Money Amount, decimal CommissionRate,
    Guid? QuoteId = null);

/// <summary>
/// Births of payments « Attendu » (Payments module, lot 4): the deposit when the prestation is scheduled, the
/// balance when it is validated. Joins the caller's unit of work.
/// </summary>
public interface IPaymentPlanner
{
    Task ExpectAsync(PaymentExpectation expectation, CancellationToken cancellationToken = default);
}

/// <summary>The payments of a prestation as one of its parties sees them (schema payment), for EP-066.</summary>
public interface IPaymentLedger
{
    Task<IReadOnlyList<object>> ForPrestationAsync(Guid prestationId, Guid viewerId, CancellationToken cancellationToken = default);
}
