using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Modules.Transactions.Domain;
using ServNova.Modules.Transactions.Features.Deliveries;
using ServNova.Modules.Transactions.Features.Prestations;
using ServNova.Modules.Transactions.Infrastructure;
using ServNova.Platform.Idempotency;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Transactions.Features.Quotes;

public sealed record QuoteLineView(string Designation, int Quantity, Money UnitPrice, Money Total);

/// <summary>Schema quote: the tools and materials that the terms or a proposal detail (D91).</summary>
public sealed record QuoteView(IReadOnlyList<QuoteLineView> Lines, Money Total)
{
    /// <summary>Null when nothing was detailed.</summary>
    public static QuoteView? Of(IReadOnlyCollection<QuoteLine> lines, string currency)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines.Count == 0
            ? null
            : new QuoteView(
                lines.OrderBy(l => l.Position)
                    .Select(l => new QuoteLineView(l.Designation, l.Quantity, new Money(l.UnitPrice, currency), new Money(l.Total, currency))).ToList(),
                new Money(QuoteRules.Total(lines), currency));
    }
}

/// <summary>Schema supplementaryQuote (EP-066, EP-140 to EP-143).</summary>
public sealed record SupplementaryQuoteView(
    Guid Id, string Reason, IReadOnlyList<QuoteLineView> Lines, Money Total, QuoteStatus Status, string? RefusalReason,
    DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt)
{
    public static SupplementaryQuoteView Of(SupplementaryQuote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return new SupplementaryQuoteView(quote.Id, quote.Reason, QuoteView.Of(quote.Lines, quote.Currency)!.Lines, quote.Total, quote.Status,
            quote.RefusalReason, quote.CreatedAt, quote.DecidedAt);
    }
}

public sealed record QuotePriceInput(long? Amount, string? Currency);

/// <summary>Schema quoteLineInput (EP-044, EP-045, EP-052, EP-140).</summary>
public sealed record QuoteLineInput(string? Designation, int? Quantity, QuotePriceInput? UnitPrice);

public static class QuoteInputs
{
    /// <summary>The lines sent, numbered in their order; null when the field was left out. A price without a currency takes that of the terms.</summary>
    public static IReadOnlyList<QuoteLine>? Lines(IReadOnlyList<QuoteLineInput>? input, string currency)
    {
        if (input is null)
            return null;
        if (input.Count > QuoteRules.MaxLines)
            throw DomainException.Invalid("quote", FieldCodes.TooLong);
        var lines = new List<QuoteLine>();
        foreach (var line in input)
        {
            if (line is null)
                throw DomainException.Invalid("quote", FieldCodes.Required);
            if (line.UnitPrice?.Currency is { Length: > 0 } c && !string.Equals(c, currency, StringComparison.OrdinalIgnoreCase))
                throw DomainException.Invalid("quote.unitPrice", FieldCodes.NotAllowed);
            lines.Add(new QuoteLine(lines.Count + 1, line.Designation, line.Quantity, line.UnitPrice?.Amount));
        }

        return lines;
    }
}

public sealed record SupplementaryQuoteRequest(string? Reason, IReadOnlyList<QuoteLineInput>? Quote);

/// <summary>
/// EP-140 to EP-143 (D91): the provider sends a supplementary quote while the prestation is scheduled or in progress,
/// one at a time; the client accepts it (a payment « Complement » is then expected) or refuses it; the provider can
/// withdraw it before the answer. Each action raises the version of the prestation, so that a quote is never answered
/// while the prestation is being completed or revoked.
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/prestations/{id:guid}/quotes")]
public sealed class SupplementaryQuotesEndpoint(
    ITransactionsDb db, TimeProvider clock, ICurrentUser current, INotifier notifier, IUserDirectory users, IPaymentPlanner payments) : ControllerBase
{
    /// <summary>EP-140: the provider asks for more articles, with a reason.</summary>
    [HttpPost]
    [EnableRateLimiting(Policies.StrictRateLimit)]
    [Idempotent]
    public async Task<IActionResult> Send(Guid id, SupplementaryQuoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (prestation, party) = await PrestationAccess.ForPartyAsync(db, id, current.Id, cancellationToken);
        prestation.RecordQuoteAction(clock, party, Party.Provider);
        if (await db.SupplementaryQuotes.AnyAsync(q => q.PrestationId == id && q.Status == QuoteStatus.EnAttente, cancellationToken))
            throw new DomainException("QUOTE_PENDING");
        var quote = new SupplementaryQuote(clock, id, prestation.Terms.Currency, request.Reason, QuoteInputs.Lines(request.Quote, prestation.Terms.Currency) ?? []);
        db.SupplementaryQuotes.Add(quote);
        await NotifyAsync(prestation, prestation.ClientId, NotificationType.DevisRecu, "quote.received", quote, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, SupplementaryQuoteView.Of(quote));
    }

    /// <summary>EP-141: the client accepts; the amount is owed to the provider, on top of the agreed price.</summary>
    [HttpPost("{quoteId:guid}/accept")]
    public Task<SupplementaryQuoteView> Accept(Guid id, Guid quoteId, CancellationToken cancellationToken) =>
        ApplyAsync(id, quoteId, Party.Client, async (prestation, quote) =>
        {
            quote.Accept(clock);
            await payments.ExpectAsync(new PaymentExpectation(prestation.Id, prestation.Reference, prestation.ClientId, prestation.ProviderId,
                ExpectedPaymentKind.Supplement, quote.Total, prestation.Terms.CommissionRate, quote.Id), cancellationToken);
            await NotifyAsync(prestation, prestation.ProviderId, NotificationType.DevisAccepte, "quote.accepted", quote, cancellationToken);
        }, cancellationToken);

    /// <summary>EP-142: the client refuses (reason optional); nothing is owed and the prestation goes on as agreed.</summary>
    [HttpPost("{quoteId:guid}/refuse")]
    public Task<SupplementaryQuoteView> Refuse(Guid id, Guid quoteId, ReasonRequest? request, CancellationToken cancellationToken) =>
        ApplyAsync(id, quoteId, Party.Client, async (prestation, quote) =>
        {
            quote.Refuse(clock, request?.Reason);
            await NotifyAsync(prestation, prestation.ProviderId, NotificationType.DevisRefuse, "quote.refused", quote, cancellationToken);
        }, cancellationToken);

    /// <summary>EP-143: the provider withdraws it before the client's answer.</summary>
    [HttpPost("{quoteId:guid}/withdraw")]
    public Task<SupplementaryQuoteView> Withdraw(Guid id, Guid quoteId, CancellationToken cancellationToken) =>
        ApplyAsync(id, quoteId, Party.Provider, (_, quote) =>
        {
            quote.Withdraw(clock);
            return Task.CompletedTask;
        }, cancellationToken);

    private async Task<SupplementaryQuoteView> ApplyAsync(
        Guid id, Guid quoteId, Party allowed, Func<Prestation, SupplementaryQuote, Task> action, CancellationToken cancellationToken)
    {
        var (prestation, party) = await PrestationAccess.ForPartyAsync(db, id, current.Id, cancellationToken);
        var quote = await db.SupplementaryQuotes.SingleOrDefaultAsync(q => q.Id == quoteId && q.PrestationId == id, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        if (party != allowed)
            throw new DomainException("FORBIDDEN");
        if (quote.Status != QuoteStatus.EnAttente)
            throw new DomainException("QUOTE_NOT_PENDING");
        prestation.RecordQuoteAction(clock, party, allowed);
        await action(prestation, quote);
        await db.SaveChangesAsync(cancellationToken);
        return SupplementaryQuoteView.Of(quote);
    }

    private async Task NotifyAsync(
        Prestation prestation, Guid recipient, NotificationType type, string template, SupplementaryQuote quote, CancellationToken cancellationToken)
    {
        var cards = await users.CardsAsync([recipient], cancellationToken);
        notifier.Notify(recipient, cards.GetValueOrDefault(recipient)?.Language, type, template,
            new Dictionary<string, string>
            {
                ["reference"] = prestation.Reference,
                ["amount"] = Amounts.Format(quote.Total),
                ["reason"] = quote.RefusalReason ?? "",
            },
            prestation.Id);
    }
}
