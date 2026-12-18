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
