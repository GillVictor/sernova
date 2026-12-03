namespace ServNova.SharedKernel.Pagination;

/// <summary>Answer of a paged list (contract, "Pagination"): <c>{items, nextCursor}</c>.</summary>
public sealed record CursorPage<T>(IReadOnlyList<T> Items, string? NextCursor);

public static class CursorPage
{
    /// <summary>
    /// Builds the page from a query that asked for <paramref name="limit"/> + 1 items: the extra item only
    /// tells that another page exists. <paramref name="cursorKey"/> gives the sort key of the last item kept.
    /// </summary>
    public static CursorPage<T> From<T>(IReadOnlyList<T> fetched, int limit, Func<T, string> cursorKey)
    {
        ArgumentNullException.ThrowIfNull(fetched);
        ArgumentNullException.ThrowIfNull(cursorKey);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        var items = fetched.Take(limit).ToList();
        var next = fetched.Count > limit ? Cursor.Encode(cursorKey(items[^1])) : null;
        return new CursorPage<T>(items, next);
    }
}
