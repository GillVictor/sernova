using ServNova.Modules.Transactions.Contracts;

namespace ServNova.Modules.Transactions.Infrastructure;

/// <summary>Until the Payments module (lot 4): no commission exists, so none is unpaid.</summary>
public sealed class NoCommissionYet : ICommissionGate
{
    public Task<bool> HasUnpaidDueCommissionAsync(Guid beneficiaryId, CancellationToken cancellationToken = default) => Task.FromResult(false);
}

/// <summary>Until the Payments module (lot 4): no deposit can be declared, so an agreed deposit is never confirmed.</summary>
public sealed class NoDepositYet : IDepositGate
{
    public Task<bool> IsDepositConfirmedAsync(Guid prestationId, CancellationToken cancellationToken = default) => Task.FromResult(false);
}

/// <summary>Until the deliveries (lot 7): no delivery by ServNova can be confirmed.</summary>
public sealed class NoDeliveryYet : IDeliveryGate
{
    public Task<bool> IsDeliveryConfirmedAsync(Guid prestationId, CancellationToken cancellationToken = default) => Task.FromResult(false);
}

/// <summary>Without the Payments module: no payment is ever expected.</summary>
public sealed class NoPayments : IPaymentPlanner, IPaymentLedger
{
    public Task ExpectAsync(PaymentExpectation expectation, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<IReadOnlyList<object>> ForPrestationAsync(Guid prestationId, Guid viewerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<object>>([]);
}

/// <summary>Until the Payments module closes prestations (lot 5): no dispute, no review.</summary>
public sealed class NoClosureYet : IClosureLedger
{
    public Task<(object? Dispute, object? Review)> ForPrestationAsync(Guid prestationId, Guid viewerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<(object?, object?)>((null, null));
}

/// <summary>Until voie B exists (Matching): a revocation reopens nothing.</summary>
public sealed class NoProposalOrigin : IProposalOrigin
{
    public Task RevokedBeforeStartAsync(Guid proposalId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
