using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Notifications.Domain;

namespace ServNova.Modules.Notifications.Infrastructure;

/// <summary>The tables of the Notifications module (schema <c>notifications</c>), as only this module sees them (D64).</summary>
public interface INotificationsDb
{
    DbSet<Notification> Notifications { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
