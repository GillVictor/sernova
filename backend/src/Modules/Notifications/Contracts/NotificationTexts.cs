using System.Collections.Frozen;
using System.Text.Json;
using System.Text.RegularExpressions;
using ServNova.Modules.Notifications.Domain;

namespace ServNova.Modules.Notifications.Contracts;

/// <summary>
/// Texts of the notifications, read from <c>Resources/notifications.&lt;language&gt;.json</c>. A language without
/// its file falls back to French (the only one in V1). Placeholders are written <c>{name}</c>.
/// </summary>
public static partial class NotificationTexts
{
    private const string DefaultLanguage = "fr";

    private static readonly FrozenDictionary<string, FrozenDictionary<string, string>> Languages = Load();

    public static string Render(string templateKey, string? language, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var texts = Languages.GetValueOrDefault(language ?? DefaultLanguage) ?? Languages[DefaultLanguage];
        if (!texts.TryGetValue(templateKey, out var template) && !Languages[DefaultLanguage].TryGetValue(templateKey, out template))
            throw new KeyNotFoundException($"No notification text '{templateKey}'.");
        var text = Placeholder().Replace(template, m => values.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);
        return text.Length <= Notification.MaxContentLength ? text : text[..(Notification.MaxContentLength - 1)] + "…";
    }

    public static IReadOnlyCollection<string> Keys(string language = DefaultLanguage) => Languages[language].Keys;

    private static FrozenDictionary<string, FrozenDictionary<string, string>> Load()
    {
        var assembly = typeof(NotificationTexts).Assembly;
        var result = new Dictionary<string, FrozenDictionary<string, string>>();
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("notifications.", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            var language = name["notifications.".Length..^".json".Length];
            result[language] = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!.ToFrozenDictionary();
        }

        return result.ToFrozenDictionary();
    }

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Placeholder();
}

public static class NotifierExtensions
{
    /// <summary>Renders the text in the recipient's language and adds the notification to the unit of work.</summary>
    public static void Notify(
        this INotifier notifier, Guid recipientId, string? language, NotificationType type, string templateKey,
        IReadOnlyDictionary<string, string> values, Guid? prestationId = null)
    {
        ArgumentNullException.ThrowIfNull(notifier);
        notifier.Notify(new NotificationRequest(recipientId, type, templateKey, NotificationTexts.Render(templateKey, language, values), prestationId));
    }
}
