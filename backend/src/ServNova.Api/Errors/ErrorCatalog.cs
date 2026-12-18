using System.Collections.Frozen;
using System.Text.Json;

namespace ServNova.Api.Errors;

/// <summary>
/// Error codes of the contract (D42): read from <c>docs/reference/error-codes.json</c>, embedded at build
/// time, so the HTTP status and the French title of a code always come from the contract.
/// </summary>
public static class ErrorCatalog
{
    public sealed record Entry(string Code, int Status, string Title);

    private static readonly FrozenDictionary<string, Entry> Entries = Load();

    public static IReadOnlyCollection<Entry> All => Entries.Values;

    public static Entry Get(string code) =>
        Entries.TryGetValue(code, out var entry)
            ? entry
            : throw new InvalidOperationException($"The error code {code} is not in the contract (error-codes.json).");

    public static bool Contains(string code) => Entries.ContainsKey(code);

    private static FrozenDictionary<string, Entry> Load()
    {
        using var stream = typeof(ErrorCatalog).Assembly.GetManifestResourceStream("ServNova.Api.error-codes.json")
            ?? throw new InvalidOperationException("error-codes.json is not embedded in the API.");
        var items = JsonSerializer.Deserialize<List<Entry>>(stream, JsonSerializerOptions.Web) ?? [];
        return items.ToFrozenDictionary(e => e.Code);
    }
}
