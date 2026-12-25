using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;
using ServNova.Modules.Transactions.Domain;
using ServNova.Modules.Transactions.Features.Prestations;
using ServNova.Modules.Transactions.Infrastructure;
using ServNova.Platform.Idempotency;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Transactions.Features.Messages;

/// <summary>Schema message: the author is given as a role, never as a person's identity.</summary>
public sealed record MessageView(Guid Id, string Author, bool Mine, string Text, DateTimeOffset SentAt, DateTimeOffset? ReadAt)
{
    public static MessageView Of(Prestation prestation, Message message, Guid viewerId) =>
        new(message.Id, PrestationViewer.ActorRole(prestation, message.AuthorId), message.AuthorId == viewerId, message.Text, message.CreatedAt, message.ReadAt);
}

/// <summary>Schema conversation (EP-129), newest message first.</summary>
public sealed record ConversationView(
    Guid PrestationId, string Role, string? CounterpartName, bool CanWrite, int UnreadCount, IReadOnlyList<MessageView> Messages, string? NextCursor);

/// <summary>Counts the messages a party received and has not read, for the prestation views (EP-065, EP-066).</summary>
public sealed class UnreadMessages(ITransactionsDb db)
{
    public async Task<IReadOnlyDictionary<Guid, int>> CountAsync(IReadOnlyCollection<Guid> prestationIds, Guid readerId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prestationIds);
        if (prestationIds.Count == 0)
            return new Dictionary<Guid, int>();
        return await db.Messages.AsNoTracking()
            .Where(m => prestationIds.Contains(m.PrestationId) && m.AuthorId != readerId && m.ReadAt == null)
            .GroupBy(m => m.PrestationId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
    }
}

public sealed record SendMessageRequest(string? Text);

public sealed class SendMessageValidator : AbstractValidator<SendMessageRequest>
{
    public SendMessageValidator() => RuleFor(r => r.Text).NotEmpty().MaximumLength(Message.MaxTextLength);
}

/// <summary>
/// The conversation of a prestation (D89): EP-129 reads it, EP-130 writes in it, EP-131 marks it read. Only the two
/// parties take part; anyone else gets 404. An administrator who resolves disputes reads it while it is contested.
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/prestations/{id:guid}/messages")]
public sealed class MessagesEndpoints(
    ITransactionsDb db, TimeProvider clock, ICurrentUser current, PrestationViewer viewer, UnreadMessages unread, INotifier notifier,
    IUserDirectory users, IActionLog actionLog) : ControllerBase
{
    private const string ResolveDisputes = "disputes.resolve";

    /// <summary>Most messages one author may send in a prestation within <see cref="Window"/> (anti-abuse).</summary>
    public const int MaxPerWindow = 20;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    [HttpGet]
    public async Task<ConversationView> Get(Guid id, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var me = current.Id;
        var prestation = await db.Prestations.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        var party = prestation.PartyOf(me);
        if (party is null)
        {
            if (prestation.Status != PrestationStatus.Contestee || !(await current.GetPermissionsAsync(cancellationToken)).Contains(ResolveDisputes))
                throw new DomainException("NOT_FOUND");
            // Private exchanges: the journal keeps who read them.
            actionLog.Record(new ActionRecord(me, "messages.read", "prestation", id.ToString()));
            await db.SaveChangesAsync(cancellationToken);
        }

        var query = db.Messages.AsNoTracking().Where(m => m.PrestationId == id);
        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var before))
                throw DomainException.Invalid("cursor");
            query = query.Where(m => m.Id.CompareTo(before) < 0);
        }

        var rows = await query.OrderByDescending(m => m.Id).Take(take + 1).ToListAsync(cancellationToken);
        var page = CursorPage.From(rows.Select(m => MessageView.Of(prestation, m, me)).ToList(), take, m => m.Id.ToString());
        if (party is null)
            return new ConversationView(id, Roles.Admin, null, false, 0, page.Items, page.NextCursor);

        var names = await viewer.CounterpartNamesAsync([prestation], me, cancellationToken);
        var count = (await unread.CountAsync([id], me, cancellationToken)).GetValueOrDefault(id);
        return new ConversationView(id, Roles.Of(party.Value), names.GetValueOrDefault(id), prestation.AcceptsMessages, count, page.Items, page.NextCursor);
    }

    [HttpPost]
    [Idempotent]
    public async Task<IActionResult> Post(Guid id, SendMessageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var me = current.Id;
        var (prestation, party) = await PrestationAccess.ForPartyAsync(db, id, me, cancellationToken);
        if (!prestation.AcceptsMessages)
            throw new DomainException("CONVERSATION_CLOSED");

        var now = clock.GetUtcNow();
        var since = now - Window;
        var recent = db.Messages.Where(m => m.PrestationId == id && m.AuthorId == me && m.CreatedAt > since);
        if (await recent.CountAsync(cancellationToken) >= MaxPerWindow)
            throw new RateLimitedException(await recent.MinAsync(m => m.CreatedAt, cancellationToken) + Window - now);

        // One notification per batch of unread messages, not one per message.
        var alreadyTold = await db.Messages.AnyAsync(m => m.PrestationId == id && m.AuthorId == me && m.ReadAt == null, cancellationToken);
        var message = new Message(clock, id, me, request.Text);
        db.Messages.Add(message);
        if (!alreadyTold)
        {
            var recipient = party == Party.Client ? prestation.ProviderId : prestation.ClientId;
            var language = (await users.CardsAsync([recipient], cancellationToken)).GetValueOrDefault(recipient)?.Language;
            notifier.Notify(recipient, language, NotificationType.NouveauMessage, party == Party.Client ? "message.from-client" : "message.from-provider",
                new Dictionary<string, string> { ["reference"] = prestation.Reference, ["title"] = prestation.Title }, id);
        }

        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, MessageView.Of(prestation, message, me));
    }

    [HttpPost("read")]
    public async Task<IActionResult> Read(Guid id, CancellationToken cancellationToken)
    {
        var me = current.Id;
        await PrestationAccess.ForPartyAsync(db, id, me, cancellationToken);
        var now = clock.GetUtcNow();
        await db.Messages.Where(m => m.PrestationId == id && m.AuthorId != me && m.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ReadAt, now).SetProperty(m => m.ModifiedAt, now), cancellationToken);
        return NoContent();
    }
}
