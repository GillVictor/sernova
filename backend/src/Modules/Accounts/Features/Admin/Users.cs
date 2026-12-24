using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Features.MyAccount;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.Admin;

/// <summary>An account as an administrator sees it (users.manage), with its capacities and admin permissions (lot 8).</summary>
public sealed record AdminUserView(
    UserView User, AccountStatus Status, DateTimeOffset? LastLoginAt, IReadOnlyList<Capacity>? Capacities = null, IReadOnlyList<string>? Permissions = null);

internal static class AdminUserViews
{
    /// <summary>Capacities (Client always, Prestataire and Livreur when their profile is active) and permission codes, for a page of users.</summary>
    public static async Task<IReadOnlyDictionary<Guid, (IReadOnlyList<Capacity> Capacities, IReadOnlyList<string> Permissions)>> ExtrasAsync(
        IAccountsDb db, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var providers = await db.ProviderProfiles.Where(p => ids.Contains(p.Id) && p.Status == ProfileStatus.Actif).Select(p => p.Id).ToListAsync(cancellationToken);
        var couriers = await db.CourierProfiles.Where(p => ids.Contains(p.Id) && p.Status == ProfileStatus.Actif).Select(p => p.Id).ToListAsync(cancellationToken);
        var permissions = await db.UserPermissions.Where(p => ids.Contains(p.UserId)).Select(p => new { p.UserId, p.Permission!.Code })
            .ToListAsync(cancellationToken);
        return ids.ToDictionary(id => id, id =>
        {
            var capacities = new List<Capacity> { Capacity.Client };
            if (providers.Contains(id))
                capacities.Add(Capacity.Prestataire);
            if (couriers.Contains(id))
                capacities.Add(Capacity.Livreur);
            return ((IReadOnlyList<Capacity>)capacities,
                (IReadOnlyList<string>)permissions.Where(p => p.UserId == id).Select(p => p.Code).Order(StringComparer.Ordinal).ToList());
        });
    }

    public static async Task<AdminUserView> OfAsync(IAccountsDb db, User user, CancellationToken cancellationToken)
    {
        var extras = (await ExtrasAsync(db, [user.Id], cancellationToken))[user.Id];
        return new AdminUserView(await UserView.OfAsync(db, user, cancellationToken), user.Status, user.LastLoginAt, extras.Capacities, extras.Permissions);
    }
}

/// <summary>EP-079: GET /admin/users (users.manage). Newest first, keyset pagination on the UUID v7.</summary>
[ApiController]
[RequirePermission("users.manage")]
[Route(Policies.ApiBase + "/admin/users")]
public sealed class ListUsersEndpoint(IAccountsDb db) : ControllerBase
{
    [HttpGet]
    public async Task<CursorPage<AdminUserView>> Get(string? q, AccountStatus? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var query = db.Users.AsQueryable();
        if (status is not null)
            query = query.Where(u => u.Status == status);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var text = q.Trim().ToLowerInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
            query = query.Where(u => u.DisplayName.ToLower().Contains(text) || u.Phone.Contains(text)
                || (u.Email != null && u.Email.ToLower().Contains(text)));
#pragma warning restore CA1304, CA1311, CA1862
        }

        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var after))
                throw DomainException.Invalid("cursor");
            query = query.Where(u => u.Id.CompareTo(after) < 0);
        }

        var users = await query.OrderByDescending(u => u.Id).Take(take + 1).ToListAsync(cancellationToken);
        var codes = await db.Countries.ToDictionaryAsync(c => c.Id, c => c.Code, cancellationToken);
        var extras = await AdminUserViews.ExtrasAsync(db, users.Select(u => u.Id).ToList(), cancellationToken);
        var views = users.Select(u => new AdminUserView(
            new UserView(u.Id, u.Phone, u.Email, u.DisplayName, u.Language, u.CountryId is { } c ? codes.GetValueOrDefault(c) : null,
                u.PhoneVerified, u.EmailVerified, u.PreferredPaymentMode, u.CreatedAt),
            u.Status, u.LastLoginAt, extras[u.Id].Capacities, extras[u.Id].Permissions)).ToList();
        return CursorPage.From(views, take, v => v.User.Id.ToString());
    }
}

public sealed record SuspendRequest(string Reason);

public sealed class SuspendValidator : AbstractValidator<SuspendRequest>
{
    public SuspendValidator() => RuleFor(r => r.Reason).NotEmpty().MaximumLength(500);
}

/// <summary>EP-080: POST /admin/users/{id}/suspend (users.manage). Revokes every token; acts within a minute everywhere.</summary>
[ApiController]
[RequirePermission("users.manage")]
[Route(Policies.ApiBase + "/admin/users")]
public sealed class SuspendUserEndpoint(
    IAccountsDb db, TimeProvider clock, ICurrentUser current, TokenService tokens, AccountCache cache, IActionLog actionLog) : ControllerBase
{
    [HttpPost("{id:guid}/suspend")]
    public async Task<AdminUserView> Post(Guid id, SuspendRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (id == current.Id)
            throw new DomainException("CANNOT_SUSPEND_SELF");
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (user.Status != AccountStatus.Suspendu)
        {
            user.Suspend(clock);
            await tokens.RevokeAllAsync(user.Id, cancellationToken);
            actionLog.Record(new ActionRecord(current.Id, "users.suspend", "user", user.Id.ToString(),
                JsonSerializer.Serialize(new { reason = request.Reason.Trim() })));
            await db.SaveChangesAsync(cancellationToken);
            cache.Invalidate(user.Id);
        }

        return await AdminUserViews.OfAsync(db, user, cancellationToken);
    }
}

/// <summary>EP-081: POST /admin/users/{id}/reactivate (users.manage).</summary>
[ApiController]
[RequirePermission("users.manage")]
[Route(Policies.ApiBase + "/admin/users")]
public sealed class ReactivateUserEndpoint(IAccountsDb db, TimeProvider clock, ICurrentUser current, AccountCache cache, IActionLog actionLog) : ControllerBase
{
    [HttpPost("{id:guid}/reactivate")]
    public async Task<AdminUserView> Post(Guid id, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (user.Status != AccountStatus.Actif)
        {
            user.Reactivate(clock);
            actionLog.Record(new ActionRecord(current.Id, "users.reactivate", "user", user.Id.ToString()));
            await db.SaveChangesAsync(cancellationToken);
            cache.Invalidate(user.Id);
        }

        return await AdminUserViews.OfAsync(db, user, cancellationToken);
    }
}
