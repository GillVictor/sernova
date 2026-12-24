using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.Admin;

/// <summary>A line of the journal with the actor's display name (never a phone number); null actor = the system.</summary>
public sealed record JournalLineView(
    Guid Id, Guid? ActorId, string? ActorName, string Action, string ObjectType, string ObjectId, DateTimeOffset OccurredAt, JsonElement? Details);

/// <summary>EP-093: GET /admin/journal (journal.read). Read only, newest first; no route changes a line.</summary>
[ApiController]
[RequirePermission("journal.read")]
[Route(Policies.ApiBase + "/admin/journal")]
public sealed class JournalEndpoint(IActionLogReader log, IUserDirectory users) : ControllerBase
{
    [HttpGet]
    public async Task<CursorPage<JournalLineView>> Get(
        Guid? actorId, string? action, string? objectType, string? objectId, DateTimeOffset? from, DateTimeOffset? to, int? limit, string? cursor,
        CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        Guid? before = null;
        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var b))
                throw DomainException.Invalid("cursor");
            before = b;
        }

        if (from is { } f && to is { } t && t <= f)
            throw DomainException.Invalid("to");
        var lines = await log.ReadAsync(new ActionLogQuery(actorId, action?.Trim(), objectType?.Trim(), objectId?.Trim(), from, to, before), take + 1,
            cancellationToken);
        var names = await users.CardsAsync(lines.Select(l => l.ActorId).OfType<Guid>().Distinct().ToList(), cancellationToken);
        var views = lines.Select(l => new JournalLineView(l.Id, l.ActorId, l.ActorId is { } a ? names.GetValueOrDefault(a)?.DisplayName : null, l.Action,
            l.ObjectType, l.ObjectId, l.OccurredAt, Parse(l.DetailsJson))).ToList();
        return CursorPage.From(views, take, v => v.Id.ToString());
    }

    private static JsonElement? Parse(string? json)
    {
        if (json is null)
            return null;
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
