using ServNova.Modules.Notifications.Domain;

namespace ServNova.Modules.Notifications.Contracts;

/// <summary>A notification to send (already rendered in the recipient's language).</summary>
public sealed record NotificationRequest(
    Guid RecipientId, NotificationType Type, string TemplateKey, string Content, Guid? PrestationId = null, Guid? RequestId = null);

/// <summary>
/// Creates notifications. Like the action log, <see cref="Notify"/> only adds to the current unit of work: the
/// notification is saved with the change that causes it, or not at all.
/// </summary>
public interface INotifier
{
    void Notify(NotificationRequest request);
}
