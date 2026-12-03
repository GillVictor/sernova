namespace ServNova.Modules.Notifications.Contracts;

/// <summary>What to write in the action log. <paramref name="DetailsJson"/> is JSON, 2000 characters at most.</summary>
public sealed record ActionRecord(
    Guid? ActorId,
    string Action,
    string ObjectType,
    string ObjectId,
    string? DetailsJson = null,
    string? IpAddress = null);

/// <summary>
/// Writes to the action log. <see cref="Record"/> only adds the line to the current unit of work: it is saved
/// in the same transaction as the change it describes, so the log never tells something that did not happen.
/// </summary>
public interface IActionLog
{
    void Record(ActionRecord record);
}
