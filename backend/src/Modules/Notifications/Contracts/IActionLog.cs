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

/// <summary>A line of the action log, as read back (EP-093).</summary>
public sealed record ActionLine(
    Guid Id, Guid? ActorId, string Action, string ObjectType, string ObjectId, DateTimeOffset OccurredAt, string? DetailsJson, string? IpAddress);

/// <summary>Filters of EP-093; every one is optional. <paramref name="Before"/> is the keyset cursor (newest first).</summary>
public sealed record ActionLogQuery(
    Guid? ActorId = null, string? Action = null, string? ObjectType = null, string? ObjectId = null, DateTimeOffset? From = null,
    DateTimeOffset? To = null, Guid? Before = null);

/// <summary>Reads the action log, newest first. There is no way to change or remove a line (append only).</summary>
public interface IActionLogReader
{
    Task<IReadOnlyList<ActionLine>> ReadAsync(ActionLogQuery query, int take, CancellationToken cancellationToken = default);
}
