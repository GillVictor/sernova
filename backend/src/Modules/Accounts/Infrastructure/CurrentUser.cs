using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using ServNova.Modules.Accounts.Domain;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>
/// Account status and permissions read from the database, kept 60 seconds at most (D33, D47): a
/// suspension or a permission change acts within a minute, at once when this instance made it.
/// </summary>
public sealed class AccountCache(IMemoryCache cache)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    public async Task<AccountStatus?> GetStatusAsync(IAccountsDb db, Guid userId, CancellationToken cancellationToken) =>
        await cache.GetOrCreateAsync(StatusKey(userId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Lifetime;
            return await db.Users.Where(u => u.Id == userId).Select(u => (AccountStatus?)u.Status).SingleOrDefaultAsync(cancellationToken);
        });

    public async Task<IReadOnlySet<string>> GetPermissionsAsync(IAccountsDb db, Guid userId, CancellationToken cancellationToken) =>
        (await cache.GetOrCreateAsync(PermissionsKey(userId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Lifetime;
            var codes = await db.UserPermissions.Where(p => p.UserId == userId).Select(p => p.Permission!.Code).ToListAsync(cancellationToken);
            return (IReadOnlySet<string>)codes.ToHashSet(StringComparer.Ordinal);
        }))!;

    public void Invalidate(Guid userId)
    {
        cache.Remove(StatusKey(userId));
        cache.Remove(PermissionsKey(userId));
    }

    private static string StatusKey(Guid id) => "accounts:status:" + id.ToString("N");

    private static string PermissionsKey(Guid id) => "accounts:permissions:" + id.ToString("N");
}

/// <summary>The caller, from the access token (sub). The database is opened only when permissions are asked.</summary>
public sealed class CurrentUser(IHttpContextAccessor accessor, IServiceProvider services, AccountCache cache) : ICurrentUser
{
    public bool IsAuthenticated => TryGetId(out _);

    public Guid Id => TryGetId(out var id) ? id : throw new DomainException("UNAUTHENTICATED");

    public Task<IReadOnlySet<string>> GetPermissionsAsync(CancellationToken cancellationToken = default) =>
        TryGetId(out var id) ? cache.GetPermissionsAsync(services.GetRequiredService<IAccountsDb>(), id, cancellationToken) : Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());

    private bool TryGetId(out Guid id)
    {
        id = Guid.Empty;
        var principal = accessor.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated != true)
            return false;
        var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(sub, out id);
    }
}

/// <summary>After authentication: a suspended (or deleted) account is refused on every route, 423 (S1-T3 point 7).</summary>
public sealed class AccountStatusMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ICurrentUser user, AccountCache cache)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(cache);
        if (user.IsAuthenticated)
        {
            var db = context.RequestServices.GetRequiredService<IAccountsDb>(); // anonymous requests never open the database
            var status = await cache.GetStatusAsync(db, user.Id, context.RequestAborted);
            if (status is null)
                throw new DomainException("UNAUTHENTICATED");
            if (status == AccountStatus.Suspendu)
                throw new DomainException("ACCOUNT_SUSPENDED");
        }

        await next(context);
    }
}
