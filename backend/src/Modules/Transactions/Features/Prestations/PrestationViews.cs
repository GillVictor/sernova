using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Transactions.Domain;
using ServNova.Modules.Transactions.Features.Quotes;
using ServNova.Modules.Transactions.Infrastructure;
using ServNova.SharedKernel;

namespace ServNova.Modules.Transactions.Features.Prestations;

/// <summary>Schema prestationSummary (EP-065).</summary>
public sealed record PrestationSummaryView(
    Guid Id, string Reference, PrestationOrigin Origin, string Title, PrestationStatus Status, string? CounterpartName,
    Money? Total, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int UnreadMessages);

/// <summary>The frozen terms (ConditionsFigees). The commission rate concerns the provider only.</summary>
public sealed record TermsView(
    string Description, Money Price, Money? Deposit, string? Delay, DateTimeOffset? StartsAt, Modality Modality, string? Place,
    HandoverMode? HandoverMode, Money? DeliveryFee, decimal? CommissionRate, QuoteView? Quote = null);

/// <summary>Schema prestation (EP-066 and the answers of the transitions), with its payments (schema payment, lot 4).</summary>
public sealed record PrestationView(
    Guid Id, string Reference, PrestationOrigin Origin, Guid? OrderId, string Title, PrestationStatus Status, string Role,
    string? CounterpartName, TermsView Terms, DateTimeOffset? TermsDeadline, DateTimeOffset? ValidationDeadline,
    IReadOnlyList<object> Payments, int Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    string? RevokedBy = null, DateTimeOffset? ResumeProposedAt = null, object? Dispute = null, object? Review = null, object? Delivery = null,
    int UnreadMessages = 0,
    IReadOnlyList<SupplementaryQuoteView>? SupplementaryQuotes = null);

/// <summary>Schema statusHistory (EP-067): who acted is given as a role, never as a person's identity.</summary>
public sealed record StatusHistoryView(string? From, string To, string Actor, string? Reason, DateTimeOffset At);

/// <summary>Schema evidence (EP-063, EP-068). A file is read through EP-114 (signed link).</summary>
public sealed record EvidenceView(Guid Id, EvidenceType Type, Guid? FileId, string? Url, string? Description, string Author, DateTimeOffset CreatedAt);

public static class Roles
{
    public const string Client = "client";
    public const string Provider = "provider";
    public const string System = "system";
    public const string Admin = "admin";

    public static string Of(Party party) => party switch
    {
        Party.Client => Client,
        Party.Provider => Provider,
        Party.Admin => Admin,
        _ => System,
    };
}

/// <summary>Builds the views: names of the other party come from Accounts, never their contact details.</summary>
public sealed class PrestationViewer(
    Infrastructure.ITransactionsDb db, IUserDirectory users, IProviderDirectory providers, Platform.IPlatformParameters parameters,
    Contracts.IPaymentLedger payments, Contracts.IClosureLedger closure, Deliveries.DeliveryViewer deliveries,
    Messages.UnreadMessages unread)
{
    public async Task<IReadOnlyDictionary<Guid, string>> CounterpartNamesAsync(IEnumerable<Prestation> prestations, Guid viewerId, CancellationToken cancellationToken)
    {
        var list = prestations.ToList();
        var clientIds = list.Where(p => p.ClientId != viewerId).Select(p => p.ClientId).Distinct().ToList();
        var providerIds = list.Where(p => p.ProviderId != viewerId).Select(p => p.ProviderId).Distinct().ToList();
        var clientCards = await users.CardsAsync(clientIds, cancellationToken);
        var providerCards = await providers.CardsAsync(providerIds, cancellationToken);
        var names = new Dictionary<Guid, string>();
        foreach (var p in list)
        {
            var name = p.ClientId == viewerId ? providerCards.GetValueOrDefault(p.ProviderId)?.BusinessName : clientCards.GetValueOrDefault(p.ClientId)?.DisplayName;
            if (name is not null)
                names[p.Id] = name;
        }

        return names;
    }

    public async Task<PrestationView> ViewAsync(Prestation p, Guid viewerId, Party party, CancellationToken cancellationToken)
    {
        var names = await CounterpartNamesAsync([p], viewerId, cancellationToken);
        var t = p.Terms;
        var terms = new TermsView(t.Description, t.Total, t.DepositAmount, t.Delay, t.StartsAt, t.Modality, t.Place, t.HandoverMode,
            t.DeliveryFeeAmount, party == Party.Client ? null : t.CommissionRate, QuoteView.Of(p.QuoteLines, t.Currency));
        DateTimeOffset? termsDeadline = p.Status == PrestationStatus.EnAttenteDeValidation
            ? p.CreatedAt + TimeSpan.FromHours(await parameters.GetIntAsync(Platform.ParameterKeys.TermsValidationHours, cancellationToken))
            : null;
        var (dispute, review) = await closure.ForPrestationAsync(p.Id, viewerId, cancellationToken);
        // Lot 7: the delivery by ServNova of a sale, as the party sees it (an administrator sees it as the client would, without the code).
        var delivery = await db.Deliveries.AsNoTracking().SingleOrDefaultAsync(d => d.PrestationId == p.Id, cancellationToken);
        var quotes = await db.SupplementaryQuotes.AsNoTracking().Where(q => q.PrestationId == p.Id).OrderBy(q => q.CreatedAt).ThenBy(q => q.Id).ToListAsync(cancellationToken);
        return new PrestationView(p.Id, p.Reference, p.Origin, p.OrderId, p.Title, p.Status, Roles.Of(party), names.GetValueOrDefault(p.Id),
            terms, termsDeadline, p.ValidationDeadline, await payments.ForPrestationAsync(p.Id, viewerId, cancellationToken), p.Version, p.CreatedAt, p.ModifiedAt,
            p.Status == PrestationStatus.Revoquee ? ActorRole(p, await RevokerAsync(p.Id, cancellationToken)) : null, p.ResumeProposedAt,
            dispute, review, delivery is null ? null : await deliveries.ViewAsync(delivery, viewerId, cancellationToken),
            party is Party.Client or Party.Provider ? (await unread.CountAsync([p.Id], viewerId, cancellationToken)).GetValueOrDefault(p.Id) : 0,
            quotes.Select(SupplementaryQuoteView.Of).ToList());
    }

    /// <summary>Who moved the prestation to Revoquee (history); null for the system.</summary>
    public Task<Guid?> RevokerAsync(Guid prestationId, CancellationToken cancellationToken) =>
        db.StatusHistory.Where(h => h.ObjectType == TrackedObject.Prestation && h.ObjectId == prestationId && h.To == nameof(PrestationStatus.Revoquee))
            .Select(h => h.ActorId).FirstOrDefaultAsync(cancellationToken);

    public static PrestationSummaryView Summary(Prestation p, string? counterpartName, int unreadMessages = 0) =>
        new(p.Id, p.Reference, p.Origin, p.Title, p.Status, counterpartName, p.Terms.Total, p.CreatedAt, p.ModifiedAt, unreadMessages);

    public static string ActorRole(Prestation p, Guid? actorId) =>
        actorId is null ? Roles.System : actorId == p.ClientId ? Roles.Client : actorId == p.ProviderId ? Roles.Provider : Roles.Admin;
}

/// <summary>Reads a prestation for one of its parties; anyone else gets 404, so the prestation's existence is not revealed.</summary>
public static class PrestationAccess
{
    public static async Task<(Prestation Prestation, Party Party)> ForPartyAsync(ITransactionsDb db, Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var prestation = await db.Prestations.SingleOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        var party = prestation.PartyOf(userId) ?? throw new DomainException("NOT_FOUND");
        return (prestation, party);
    }
}
