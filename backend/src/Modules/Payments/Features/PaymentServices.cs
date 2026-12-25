using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;
using ServNova.Modules.Payments.Domain;
using ServNova.Modules.Payments.Infrastructure;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Modules.Transactions.Domain;
using ServNova.Platform;
using ServNova.SharedKernel;

namespace ServNova.Modules.Payments.Features;

public static class PaymentPermissions
{
    public const string Supervise = "payments.supervise";
    public const string SupervisePrestations = "prestations.supervise";
}

/// <summary>Schema payment (EP-055 to EP-057, EP-121, and the « payments » of a prestation).</summary>
public sealed record PaymentView(
    Guid Id, Guid PrestationId, string PrestationReference, PaymentNature Nature, Money Amount, PaymentStatus Status, PaymentMode? Mode,
    MobileMoneyOperator? Operator, string Role, string? CounterpartName, PayeeAccountView? PayeeAccount, DateTimeOffset? DeclaredAt,
    DateTimeOffset? ConfirmedAt, DateTimeOffset? NotReceivedAt, CommissionView? Commission, int Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    Guid? QuoteId = null);

/// <summary>Where to send Mobile Money: the whole number only while the client owes the payment (decision of 2026-12-19).</summary>
public sealed record PayeeAccountView(MobileMoneyOperator Operator, string Number, bool Masked);

/// <summary>Schema commission (EP-059, EP-123).</summary>
public sealed record CommissionView(
    Guid Id, Guid PaymentId, Guid PrestationId, string PrestationReference, Money Base, decimal Rate, Money Amount, CommissionStatus Status,
    int Rank, DateTimeOffset? DueAt, DateTimeOffset? SettledAt, CollectionView? LastCollection, string? BeneficiaryName, DateTimeOffset CreatedAt);

/// <summary>The last debit attempt of a commission.</summary>
public sealed record CollectionView(int Attempt, CollectionStatus Status, string? Cause, DateTimeOffset At);

public static class PaymentRoles
{
    public const string Payer = "payer";
    public const string Beneficiary = "beneficiary";
    public const string Admin = "admin";
}

/// <summary>Builds the views of payments and commissions; names come from Accounts, never contact details except the payee account.</summary>
public sealed class PaymentViewer(IPaymentsDb db, IUserDirectory users, IProviderDirectory providers)
{
    public async Task<IReadOnlyList<PaymentView>> ViewAsync(IReadOnlyList<Payment> payments, Guid viewerId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payments);
        if (payments.Count == 0)
            return [];
        var ids = payments.Select(p => p.Id).ToList();
        var commissions = await db.Commissions.AsNoTracking().Where(c => ids.Contains(c.PaymentId)).ToListAsync(cancellationToken);
        var lastCollections = await LastCollectionsAsync(commissions.Select(c => c.Id).ToList(), cancellationToken);

        var beneficiaryIds = payments.Select(p => p.BeneficiaryId).Distinct().ToList();
        var clientIds = payments.Select(p => p.ClientId).Distinct().ToList();
        var providerCards = await providers.CardsAsync(beneficiaryIds, cancellationToken);
        var userCards = await users.CardsAsync(beneficiaryIds.Concat(clientIds).Distinct().ToList(), cancellationToken);
        var accounts = new Dictionary<Guid, PayeeAccount?>();

        var views = new List<PaymentView>();
        foreach (var p in payments)
        {
            var role = p.ClientId == viewerId ? PaymentRoles.Payer : p.BeneficiaryId == viewerId ? PaymentRoles.Beneficiary : PaymentRoles.Admin;
            string? counterpart = role switch
            {
                PaymentRoles.Payer => providerCards.GetValueOrDefault(p.BeneficiaryId)?.BusinessName ?? userCards.GetValueOrDefault(p.BeneficiaryId)?.DisplayName,
                PaymentRoles.Beneficiary => userCards.GetValueOrDefault(p.ClientId)?.DisplayName,
                _ => null,
            };
            PayeeAccountView? account = null;
            if (role == PaymentRoles.Payer)
            {
                if (!accounts.TryGetValue(p.BeneficiaryId, out var payee))
                    accounts[p.BeneficiaryId] = payee = await providers.PayeeAccountAsync(p.BeneficiaryId, cancellationToken);
                if (payee is not null)
                {
                    var owed = p.Status is PaymentStatus.Attendu or PaymentStatus.Declare or PaymentStatus.Conteste;
                    account = new PayeeAccountView(payee.Operator, owed ? payee.Number : MobileNumbers.Mask(payee.Number), !owed);
                }
            }

            // The commission concerns the beneficiary (and the administrators) only, never the client.
            var commission = role == PaymentRoles.Payer ? null : commissions.FirstOrDefault(c => c.PaymentId == p.Id);
            views.Add(new PaymentView(p.Id, p.PrestationId, p.PrestationReference, p.Nature, p.Total, p.Status, p.Mode, p.Operator, role, counterpart,
                account, p.DeclaredAt, p.ConfirmedAt, p.NotReceivedAt,
                commission is null ? null : Commission(commission, lastCollections.GetValueOrDefault(commission.Id), null),
                p.Version, p.CreatedAt, p.ModifiedAt, p.QuoteId));
        }

        return views;
    }

    public async Task<IReadOnlyDictionary<Guid, CollectionAttempt>> LastCollectionsAsync(IReadOnlyCollection<Guid> commissionIds, CancellationToken cancellationToken)
    {
        if (commissionIds.Count == 0)
            return new Dictionary<Guid, CollectionAttempt>();
        var rows = await db.Collections.AsNoTracking().Where(c => commissionIds.Contains(c.CommissionId)).ToListAsync(cancellationToken);
        return rows.GroupBy(c => c.CommissionId).ToDictionary(g => g.Key, g => g.MaxBy(c => c.Attempt)!);
    }

    public static CommissionView Commission(Commission c, CollectionAttempt? last, string? beneficiaryName) =>
        new(c.Id, c.PaymentId, c.PrestationId, c.PrestationReference, c.BaseAmount, c.Rate, c.Total, c.Status, c.Rank, c.DueAt, c.SettledAt,
            last is null ? null : new CollectionView(last.Attempt, last.Status, last.Cause, last.ModifiedAt), beneficiaryName, c.CreatedAt);
}

/// <summary>
/// The component of the payment machine (state machine, section 4): after a transition, the history line (object
/// « Paiement ») and the notification of the other side; on « Confirme », the commission (section 5).
/// </summary>
public sealed class PaymentMachine(IPaymentsDb db, TimeProvider clock, IStatusHistory history, INotifier notifier, IUserDirectory users, IPlatformParameters parameters)
{
    public async Task AppliedAsync(Payment payment, PaymentTransition transition, Guid? actorId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(transition);
        await history.RecordAsync(TrackedObject.Paiement, payment.Id, transition.From?.ToString(), transition.To.ToString(), actorId, cancellationToken: cancellationToken);
        var (template, type, recipient) = transition.To switch
        {
            PaymentStatus.Attendu => ("payment.expected", NotificationType.PaiementAttendu, payment.ClientId),
            PaymentStatus.Declare => ("payment.declared", NotificationType.PaiementDeclare, payment.BeneficiaryId),
            PaymentStatus.Confirme => ("payment.confirmed", NotificationType.PaiementConfirme, payment.ClientId),
            _ => ("payment.not-received", NotificationType.PaiementNonRecu, payment.ClientId),
        };
        // The delivery fee is paid to the courier, not to the provider (lot 7).
        if (payment.Nature == PaymentNature.FraisLivraison)
            template += ".delivery";
        await NotifyAsync(recipient, type, template, payment.PrestationReference, payment.Total, payment.PrestationId, null, cancellationToken);
        if (transition.To == PaymentStatus.Confirme)
            await ChargeCommissionAsync(payment, cancellationToken);
    }

    /// <summary>D54: the commission of the confirmed payment, exempted for the beneficiary's first operations.</summary>
    private async Task ChargeCommissionAsync(Payment payment, CancellationToken cancellationToken)
    {
        var exemptions = await parameters.GetIntAsync(ParameterKeys.Exemptions, cancellationToken);
        var rank = await db.Commissions.CountAsync(c => c.BeneficiaryId == payment.BeneficiaryId, cancellationToken) + 1;
        var commission = Domain.Commission.For(clock, payment, rank, exemptions);
        db.Commissions.Add(commission);
        if (commission.Status != CommissionStatus.Due)
            return;
        // The mandate is asked for at the first due commission: until it is approved, the beneficiary is blocked.
        var approved = await db.Mandates.AnyAsync(m => m.BeneficiaryId == payment.BeneficiaryId && m.Status == MandateStatus.Approuve, cancellationToken);
        await NotifyAsync(payment.BeneficiaryId, NotificationType.CommissionDue, approved ? "commission.due" : "commission.due.mandate",
            payment.PrestationReference, commission.Total, payment.PrestationId, null, cancellationToken);
    }

    public async Task NotifyAsync(Guid recipient, NotificationType type, string template, string reference, Money? amount, Guid? prestationId, string? cause,
        CancellationToken cancellationToken)
    {
        var cards = await users.CardsAsync([recipient], cancellationToken);
        notifier.Notify(recipient, cards.GetValueOrDefault(recipient)?.Language, type, template,
            new Dictionary<string, string>
            {
                ["reference"] = reference,
                ["amount"] = amount is { } m ? Amounts.Format(m) : "",
                ["cause"] = cause ?? "",
            },
            prestationId);
    }
}

/// <summary>Implements <see cref="IPaymentPlanner"/>: payments « Attendu » born from the frozen terms (D53).</summary>
public sealed class PaymentPlanner(IPaymentsDb db, TimeProvider clock, PaymentMachine machine) : IPaymentPlanner
{
    public async Task ExpectAsync(PaymentExpectation expectation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expectation);
        var nature = expectation.Kind switch
        {
            ExpectedPaymentKind.Deposit => PaymentNature.Acompte,
            ExpectedPaymentKind.Balance => PaymentNature.Solde,
            ExpectedPaymentKind.Supplement => PaymentNature.Complement,
            _ => PaymentNature.FraisLivraison,
        };
        var payment = new Payment(clock, expectation.PrestationId, expectation.Reference, expectation.ClientId, expectation.BeneficiaryId, nature,
            expectation.Amount, expectation.CommissionRate, expectation.QuoteId);
        db.Payments.Add(payment);
        await machine.AppliedAsync(payment, new PaymentTransition(null, PaymentStatus.Attendu), null, cancellationToken);
    }
}

/// <summary>Implements <see cref="IPaymentLedger"/>: the payments shown in the detail of a prestation (EP-066).</summary>
public sealed class PaymentLedger(IPaymentsDb db, PaymentViewer viewer) : IPaymentLedger
{
    public async Task<IReadOnlyList<object>> ForPrestationAsync(Guid prestationId, Guid viewerId, CancellationToken cancellationToken = default)
    {
        var payments = await db.Payments.AsNoTracking().Where(p => p.PrestationId == prestationId).OrderBy(p => p.CreatedAt).ToListAsync(cancellationToken);
        return [.. await viewer.ViewAsync(payments, viewerId, cancellationToken)];
    }
}

/// <summary>Guard of « EnCours » (EP-062): the deposit agreed is confirmed by the provider.</summary>
public sealed class DepositGate(IPaymentsDb db) : IDepositGate
{
    public Task<bool> IsDepositConfirmedAsync(Guid prestationId, CancellationToken cancellationToken = default) =>
        db.Payments.AnyAsync(p => p.PrestationId == prestationId && p.Nature == PaymentNature.Acompte && p.Status == PaymentStatus.Confirme, cancellationToken);
}

/// <summary>
/// D54 blocking (state machine, section 5): a due commission blocks its beneficiary when no mandate is approved, or
/// when it is still unpaid <c>delaiRegularisation</c> days after it became due (debits failing).
/// </summary>
public sealed class CommissionGate(IPaymentsDb db, TimeProvider clock, IPlatformParameters parameters) : ICommissionGate
{
    public async Task<bool> HasUnpaidDueCommissionAsync(Guid beneficiaryId, CancellationToken cancellationToken = default)
    {
        var oldestDue = await db.Commissions.Where(c => c.BeneficiaryId == beneficiaryId && c.Status == CommissionStatus.Due)
            .OrderBy(c => c.DueAt).Select(c => c.DueAt).FirstOrDefaultAsync(cancellationToken);
        if (oldestDue is null)
            return false;
        if (!await db.Mandates.AnyAsync(m => m.BeneficiaryId == beneficiaryId && m.Status == MandateStatus.Approuve, cancellationToken))
            return true;
        var grace = TimeSpan.FromDays(await parameters.GetIntAsync(ParameterKeys.RegularisationDays, cancellationToken));
        return oldestDue.Value + grace <= clock.GetUtcNow();
    }
}
