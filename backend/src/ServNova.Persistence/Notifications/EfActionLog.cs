using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;

namespace ServNova.Persistence.Notifications;

/// <summary>
/// Adds the line to the current context: it is saved with the rest of the unit of work, in the same
/// transaction as the change it describes.
/// </summary>
public sealed class EfActionLog(ServNovaDbContext context, TimeProvider clock) : IActionLog
{
    public void Record(ActionRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var entry = ActionLogEntry.Record(
            clock, record.ActorId, record.Action, record.ObjectType, record.ObjectId, record.DetailsJson, record.IpAddress);
        context.Set<ActionLogEntry>().Add(entry);
    }
}

/// <summary>EP-093: reads the log without tracking; filters on the indexed columns, keyset on the UUID v7.</summary>
public sealed class EfActionLogReader(ServNovaDbContext context) : IActionLogReader
{
    public async Task<IReadOnlyList<ActionLine>> ReadAsync(ActionLogQuery query, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var lines = context.Set<ActionLogEntry>().AsNoTracking();
        if (query.ActorId is { } actor)
            lines = lines.Where(l => l.ActorId == actor);
        if (!string.IsNullOrWhiteSpace(query.Action))
            lines = lines.Where(l => l.Action.StartsWith(query.Action));
        if (!string.IsNullOrWhiteSpace(query.ObjectType))
            lines = lines.Where(l => l.ObjectType == query.ObjectType);
        if (!string.IsNullOrWhiteSpace(query.ObjectId))
            lines = lines.Where(l => l.ObjectId == query.ObjectId);
        if (query.From is { } from)
            lines = lines.Where(l => l.OccurredAt >= from);
        if (query.To is { } to)
            lines = lines.Where(l => l.OccurredAt < to);
        if (query.Before is { } before)
            lines = lines.Where(l => l.Id.CompareTo(before) < 0);
        return await lines.OrderByDescending(l => l.Id).Take(take)
            .Select(l => new ActionLine(l.Id, l.ActorId, l.Action, l.ObjectType, l.ObjectId, l.OccurredAt, l.Details, l.IpAddress))
            .ToListAsync(cancellationToken);
    }
}
