using System.Text.Json;
using ServNova.SharedKernel;

namespace ServNova.Modules.Notifications.Domain;

/// <summary>
/// One line of the action log (dictionary: JournalAction). Append only: a line is never changed or removed;
/// the database refuses it (trigger) and no route exists for it. Never put a password, a token or a code in
/// <see cref="Details"/>.
/// </summary>
public sealed class ActionLogEntry : Entity
{
    public const int MaxActionLength = 60;
    public const int MaxObjectTypeLength = 40;
    public const int MaxObjectIdLength = 36;
    public const int MaxDetailsLength = 2000;
    public const int MaxIpAddressLength = 45;

    /// <summary>For the persistence layer only.</summary>
    private ActionLogEntry()
    {
    }

    private ActionLogEntry(
        TimeProvider clock, Guid? actorId, string action, string objectType, string objectId, string? details, string? ipAddress)
        : base(clock)
    {
        ActorId = actorId;
        Action = action;
        ObjectType = objectType;
        ObjectId = objectId;
        Details = details;
        IpAddress = ipAddress;
        OccurredAt = CreatedAt;
    }

    /// <summary>Who acted; empty when the system did.</summary>
    public Guid? ActorId { get; private set; }

    /// <summary>A code such as <c>permission.granted</c>.</summary>
    public string Action { get; private set; } = string.Empty;

    public string ObjectType { get; private set; } = string.Empty;

    public string ObjectId { get; private set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>JSON, 2000 characters at most: the values before and after.</summary>
    public string? Details { get; private set; }

    /// <summary>Origin of the request.</summary>
    public string? IpAddress { get; private set; }

    public static ActionLogEntry Record(
        TimeProvider clock, Guid? actorId, string action, string objectType, string objectId,
        string? details = null, string? ipAddress = null)
    {
        RequireText(action, MaxActionLength, nameof(action));
        RequireText(objectType, MaxObjectTypeLength, nameof(objectType));
        RequireText(objectId, MaxObjectIdLength, nameof(objectId));
        if (details is not null) RequireJson(details);
        if (ipAddress is not null && ipAddress.Length > MaxIpAddressLength)
            throw new ArgumentException($"At most {MaxIpAddressLength} characters.", nameof(ipAddress));

        return new ActionLogEntry(clock, actorId, action, objectType, objectId, details, ipAddress);
    }

    private static void RequireText(string value, int maxLength, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        if (value.Length > maxLength)
            throw new ArgumentException($"At most {maxLength} characters.", name);
    }

    private static void RequireJson(string details)
    {
        if (details.Length > MaxDetailsLength)
            throw new ArgumentException($"At most {MaxDetailsLength} characters.", nameof(details));
        try
        {
            using var document = JsonDocument.Parse(details);
        }
        catch (JsonException e)
        {
            throw new ArgumentException("The details must be valid JSON.", nameof(details), e);
        }
    }
}
