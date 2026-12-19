using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Payments.Domain;
using ServNova.Modules.Payments.Infrastructure;
using ServNova.Modules.Transactions.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Payments.Features;

/// <summary>EP-055: GET /prestations/{id}/payments. A party (or a beneficiary of one of its payments), or a supervising administrator.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/prestations")]
public sealed class ListPaymentsEndpoint(IPaymentsDb db, ICurrentUser current, IPrestationDirectory prestations, PaymentViewer viewer) : ControllerBase
{
    [HttpGet("{id:guid}/payments")]
    public async Task<IReadOnlyList<PaymentView>> Get(Guid id, CancellationToken cancellationToken)
    {
        var facts = await prestations.FindAsync(id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        var me = current.Id;
        var payments = await db.Payments.AsNoTracking().Where(p => p.PrestationId == id).OrderBy(p => p.CreatedAt).ToListAsync(cancellationToken);
        if (facts.ClientId != me && facts.ProviderId != me)
        {
            var permissions = await current.GetPermissionsAsync(cancellationToken);
            if (!permissions.Contains(PaymentPermissions.Supervise) && !permissions.Contains(PaymentPermissions.SupervisePrestations))
            {
                // A courier sees the payment made to them, nothing else of the prestation.
                payments = payments.Where(p => p.BeneficiaryId == me).ToList();
                if (payments.Count == 0)
                    throw new DomainException("NOT_FOUND");
            }
        }

        return await viewer.ViewAsync(payments, me, cancellationToken);
    }
}

public sealed record DeclarePaymentRequest(PaymentMode? Mode, MobileMoneyOperator? Operator);

/// <summary>
/// The transitions of a payment (state machine, section 4): EP-056 the client declares, EP-057 the beneficiary
/// confirms, EP-121 the beneficiary received nothing. Someone who is neither payer nor beneficiary gets 404.
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/payments")]
public sealed class PaymentActionsEndpoint(IPaymentsDb db, TimeProvider clock, ICurrentUser current, PaymentMachine machine, PaymentViewer viewer) : ControllerBase
{
    [HttpPost("{id:guid}/declare")]
    [ServNova.Platform.Idempotency.Idempotent]
    public Task<PaymentView> Declare(Guid id, DeclarePaymentRequest request, CancellationToken cancellationToken) =>
        ApplyAsync(id, p => p.Declare(clock, current.Id, request?.Mode, request?.Operator), cancellationToken);

    [HttpPost("{id:guid}/confirm")]
    public Task<PaymentView> Confirm(Guid id, CancellationToken cancellationToken) =>
        ApplyAsync(id, p => p.Confirm(clock, current.Id), cancellationToken);

    [HttpPost("{id:guid}/not-received")]
    public Task<PaymentView> NotReceived(Guid id, CancellationToken cancellationToken) =>
        ApplyAsync(id, p => p.ReportNotReceived(clock, current.Id), cancellationToken);

    private async Task<PaymentView> ApplyAsync(Guid id, Func<Payment, PaymentTransition> action, CancellationToken cancellationToken)
    {
        var me = current.Id;
        var payment = await db.Payments.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (payment is null || (payment.ClientId != me && payment.BeneficiaryId != me))
            throw new DomainException("NOT_FOUND");
        var transition = action(payment);
        await machine.AppliedAsync(payment, transition, me, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return (await viewer.ViewAsync([payment], me, cancellationToken))[0];
    }
}
