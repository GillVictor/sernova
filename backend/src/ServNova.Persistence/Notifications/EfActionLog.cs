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
