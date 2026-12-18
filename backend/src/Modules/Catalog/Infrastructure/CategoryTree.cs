using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ServNova.Modules.Catalog.Domain;

namespace ServNova.Modules.Catalog.Infrastructure;

/// <summary>Schema <c>category</c>: a node of the tree.</summary>
public sealed record CategoryView(
    Guid Id, string Name, int Order, bool Active, ServiceFamily Family, RequiredLevel MinVerificationLevel, IReadOnlyList<CategoryView> Children);

/// <summary>
/// The category tree. The public tree (active categories only, EP-021) is cached and dropped at every
/// administrative change; the administration reads the whole tree without cache (EP-115, D35).
/// </summary>
public sealed class CategoryTree(ICatalogDb db, IMemoryCache cache)
{
    private const string PublicKey = "catalog:categories:public";

    public async Task<IReadOnlyList<CategoryView>> PublicAsync(CancellationToken cancellationToken) =>
        (await cache.GetOrCreateAsync(PublicKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            return Build(await db.Categories.AsNoTracking().ToListAsync(cancellationToken), activeOnly: true);
        }))!;

    public async Task<IReadOnlyList<CategoryView>> AllAsync(CancellationToken cancellationToken) =>
        Build(await db.Categories.AsNoTracking().ToListAsync(cancellationToken), activeOnly: false);

    public void Invalidate() => cache.Remove(PublicKey);

    public static CategoryView View(Category category, IReadOnlyList<CategoryView>? children = null)
    {
        ArgumentNullException.ThrowIfNull(category);
        return new(category.Id, category.Name, category.Order, category.Active, category.Family, category.MinVerificationLevel, children ?? []);
    }

    /// <summary>An inactive category hides its whole branch in the public tree.</summary>
    private static List<CategoryView> Build(List<Category> all, bool activeOnly)
    {
        var byParent = all.Where(c => !activeOnly || c.Active).ToLookup(c => c.ParentId);
        List<CategoryView> Level(Guid? parentId) =>
            byParent[parentId].OrderBy(c => c.Order).ThenBy(c => c.Name, StringComparer.Ordinal)
                .Select(c => View(c, Level(c.Id)))
                .ToList();
        return Level(null);
    }

    /// <summary>"Parent › Child › Leaf", as in mock-up D03.</summary>
    public static async Task<Dictionary<Guid, string>> PathsAsync(ICatalogDb db, IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var all = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);
        return ids.Where(all.ContainsKey).ToDictionary(id => id, id =>
        {
            var names = new List<string>();
            for (Guid? current = id; current is { } c && all.TryGetValue(c, out var category); current = category.ParentId)
                names.Insert(0, category.Name);
            return string.Join(" › ", names);
        });
    }
}
