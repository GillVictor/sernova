using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Modules.Transactions.Domain;
using ServNova.Modules.Transactions.Infrastructure;
using ServNova.SharedKernel;

namespace ServNova.Modules.Transactions.Features.Prestations;

/// <summary>Writes the history lines (IStatusHistory) into the Transactions tables.</summary>
public sealed class StatusHistory(ITransactionsDb db, TimeProvider clock) : IStatusHistory
{
    // Lines added in this unit of work but not saved yet (one request can record several, e.g. EP-052).
    private readonly Dictionary<Guid, int> _last = [];

    public async Task RecordAsync(TrackedObject objectType, Guid objectId, string? previousStatus, string newStatus, Guid? actorId, string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (!_last.TryGetValue(objectId, out var last))
            last = await db.StatusHistory.Where(h => h.ObjectId == objectId).MaxAsync(h => (int?)h.Sequence, cancellationToken) ?? 0;
        _last[objectId] = last + 1;
        db.StatusHistory.Add(new StatusHistoryEntry(clock, objectType, objectId, last + 1, previousStatus, newStatus, actorId, reason));
    }
}

/// <summary>
/// The component of the state machine (state machine, common rules): after a transition the prestation accepted,
/// it writes the history line and notifies the other party, in the same unit of work.
/// </summary>
public sealed class PrestationMachine(ITransactionsDb db, TimeProvider clock, IStatusHistory history, INotifier notifier, IUserDirectory users, IPaymentPlanner payments)
{
    public async Task AppliedAsync(Prestation prestation, Transition transition, Guid? actorId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prestation);
        ArgumentNullException.ThrowIfNull(transition);
        await history.RecordAsync(TrackedObject.Prestation, prestation.Id, transition.From?.ToString(), transition.To.ToString(), actorId, transition.Reason, cancellationToken);
        await ExpectPaymentsAsync(prestation, transition, cancellationToken);
        await LapseQuoteAsync(prestation, transition, cancellationToken);

        var (template, type, recipients) = transition.To switch
        {
            PrestationStatus.Validee or PrestationStatus.Revoquee when transition.By == Party.Admin =>
                ("dispute.decided", NotificationType.LitigeDecide, new[] { prestation.ClientId, prestation.ProviderId }),
            PrestationStatus.Contestee => ("dispute.opened", NotificationType.LitigeOuvert, new[] { Other(prestation, transition.By) }),
            PrestationStatus.Validee when transition.By == Party.System =>
                ("prestation.auto-validated", NotificationType.PrestationConfirmee, new[] { prestation.ClientId, prestation.ProviderId }),
            PrestationStatus.Planifiee => ("terms.accepted", NotificationType.ConditionsValidees, new[] { prestation.ProviderId }),
            PrestationStatus.Revoquee when transition.By == Party.System => ("terms.expired", NotificationType.PrestationRevoquee, new[] { prestation.ClientId, prestation.ProviderId }),
            PrestationStatus.Revoquee when transition.From == PrestationStatus.EnAttenteDeValidation => ("terms.refused", NotificationType.ConditionsRefusees, new[] { prestation.ProviderId }),
            PrestationStatus.Revoquee => ("prestation.revoked", NotificationType.PrestationRevoquee, new[] { Other(prestation, transition.By) }),
            PrestationStatus.EnCours => ("prestation.started", NotificationType.PrestationDemarree, new[] { prestation.ClientId }),
            PrestationStatus.Terminee => ("prestation.completed", NotificationType.PrestationTerminee, new[] { prestation.ClientId }),
            PrestationStatus.Validee => ("prestation.validated", NotificationType.PrestationConfirmee, new[] { prestation.ProviderId }),
            _ => (null, default, Array.Empty<Guid>()),
        };
        if (template is null)
            return;
        var cards = await users.CardsAsync(recipients, cancellationToken);
        var hours = prestation.ValidationDeadline is { } deadline ? ((int)Math.Round((deadline - prestation.ModifiedAt).TotalHours)).ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        foreach (var recipient in recipients)
        {
            notifier.Notify(recipient, cards.GetValueOrDefault(recipient)?.Language, type, template,
                new Dictionary<string, string> { ["reference"] = prestation.Reference, ["reason"] = transition.Reason ?? "", ["hours"] = hours },
                prestation.Id);
        }
    }

    /// <summary>D91: a supplementary quote still waiting for the client has no object once the work is completed, contested or revoked.</summary>
    private async Task LapseQuoteAsync(Prestation prestation, Transition transition, CancellationToken cancellationToken)
    {
        if (transition.From is not (PrestationStatus.Planifiee or PrestationStatus.EnCours)
            || transition.To is not (PrestationStatus.Terminee or PrestationStatus.Contestee or PrestationStatus.Revoquee))
            return;
        var pending = await db.SupplementaryQuotes.SingleOrDefaultAsync(q => q.PrestationId == prestation.Id && q.Status == QuoteStatus.EnAttente, cancellationToken);
        pending?.Lapse(clock);
    }

    /// <summary>D75: the client is told that the provider proposes to resume a revoked prestation.</summary>
    public async Task ResumeProposedAsync(Prestation prestation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prestation);
        var cards = await users.CardsAsync([prestation.ClientId], cancellationToken);
        notifier.Notify(prestation.ClientId, cards.GetValueOrDefault(prestation.ClientId)?.Language, NotificationType.RepriseProposee, "prestation.resume-proposed",
            new Dictionary<string, string> { ["reference"] = prestation.Reference, ["title"] = prestation.Title }, prestation.Id);
    }

    /// <summary>
    /// D53: the client pays the provider directly. The deposit is expected once the prestation is scheduled, the rest
    /// of the price once it is validated (state machine, section 4). A free prestation expects nothing.
    /// </summary>
    private async Task ExpectPaymentsAsync(Prestation p, Transition transition, CancellationToken cancellationToken)
    {
        var t = p.Terms;
        var (kind, amount) = transition.To switch
        {
            PrestationStatus.Planifiee => (ExpectedPaymentKind.Deposit, t.Deposit ?? 0),
            PrestationStatus.Validee => (ExpectedPaymentKind.Balance, t.Price - (t.Deposit ?? 0)),
            _ => (ExpectedPaymentKind.Deposit, 0L),
        };
        if (amount <= 0)
            return;
        await payments.ExpectAsync(
            new PaymentExpectation(p.Id, p.Reference, p.ClientId, p.ProviderId, kind, new Money(amount, t.Currency), t.CommissionRate), cancellationToken);
    }

    private static Guid Other(Prestation p, Party by) => by == Party.Client ? p.ProviderId : p.ClientId;
}

/// <summary>Contract "Concurrence": a transition sent with If-Match must name the current version (412 VERSION_CONFLICT).</summary>
public static class Versions
{
    public static string ETag(int version) => $"\"{version}\"";

    public static void Check(HttpRequest request, int version)
    {
        ArgumentNullException.ThrowIfNull(request);
        var header = request.Headers.IfMatch.ToString();
        if (header.Length == 0 || header == "*")
            return;
        if (header.Trim() != ETag(version) && header.Trim() != version.ToString(System.Globalization.CultureInfo.InvariantCulture))
            throw new DomainException("VERSION_CONFLICT");
    }
}

/// <summary>Readable references, from a database sequence (« SN-2026-000123 »).</summary>
public static class References
{
    public static async Task<string> NextAsync(Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade database, string sequence, string prefix, TimeProvider clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(clock);
#pragma warning disable EF1002 // the sequence name is a constant of the code, never an input
        var number = await database.SqlQueryRaw<long>($"SELECT nextval('{sequence}') AS \"Value\"").SingleAsync(cancellationToken);
#pragma warning restore EF1002
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{prefix}-{clock.GetUtcNow().Year}-{number:D6}");
    }
}
