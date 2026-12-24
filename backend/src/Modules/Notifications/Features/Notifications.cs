using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;
using ServNova.Modules.Notifications.Infrastructure;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Notifications.Features;

/// <summary>Schema notification.</summary>
public sealed record NotificationView(Guid Id, NotificationType Type, string Content, bool Read, DateTimeOffset CreatedAt, Guid? PrestationId, Guid? RequestId)
{
    public static NotificationView Of(Notification n)
    {
        ArgumentNullException.ThrowIfNull(n);
        return new(n.Id, n.Type, n.Content, n.Read, n.CreatedAt, n.PrestationId, n.RequestId);
    }
}

public sealed record UnreadCountView(int Count);

/// <summary>Adds the notification to the current unit of work (see <see cref="INotifier"/>).</summary>
public sealed class Notifier(INotificationsDb db, TimeProvider clock) : INotifier
{
    public void Notify(NotificationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        db.Notifications.Add(new Notification(clock, request.RecipientId, request.Type, request.TemplateKey, request.Content,
            NotificationChannel.InApp, request.PrestationId, request.RequestId));
    }
}

/// <summary>EP-109: GET /notifications. The caller's notifications, newest first; unread=true for the unread ones only.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/notifications")]
public sealed class ListNotificationsEndpoint(INotificationsDb db, ICurrentUser current) : ControllerBase
{
    [HttpGet]
    public async Task<CursorPage<NotificationView>> Get(bool? unread, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var query = db.Notifications.AsNoTracking().Where(n => n.RecipientId == current.Id);
        if (unread == true)
            query = query.Where(n => !n.Read);
        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var after))
                throw DomainException.Invalid("cursor");
            query = query.Where(n => n.Id.CompareTo(after) < 0);
        }

        var items = await query.OrderByDescending(n => n.Id).Take(take + 1).ToListAsync(cancellationToken);
        return CursorPage.From(items.Select(NotificationView.Of).ToList(), take, v => v.Id.ToString());
    }
}

/// <summary>EP-110: GET /notifications/unread-count.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/notifications/unread-count")]
public sealed class UnreadCountEndpoint(INotificationsDb db, ICurrentUser current) : ControllerBase
{
    [HttpGet]
    public async Task<UnreadCountView> Get(CancellationToken cancellationToken) =>
        new(await db.Notifications.CountAsync(n => n.RecipientId == current.Id && !n.Read, cancellationToken));
}

/// <summary>EP-111: POST /notifications/{id}/read. Another user's notification: 404, as if it did not exist.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/notifications")]
public sealed class MarkReadEndpoint(INotificationsDb db, ICurrentUser current, TimeProvider clock) : ControllerBase
{
    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> Post(Guid id, CancellationToken cancellationToken)
    {
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.RecipientId == current.Id, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        notification.MarkRead(clock);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}

/// <summary>EP-112: POST /notifications/read-all.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/notifications/read-all")]
public sealed class MarkAllReadEndpoint(INotificationsDb db, ICurrentUser current, TimeProvider clock) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(CancellationToken cancellationToken)
    {
        var unread = await db.Notifications.Where(n => n.RecipientId == current.Id && !n.Read).ToListAsync(cancellationToken);
        foreach (var n in unread)
            n.MarkRead(clock);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
