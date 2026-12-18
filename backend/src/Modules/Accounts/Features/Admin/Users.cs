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

/// <summary>An account as an administrator sees it (users.manage).</summary>
public sealed record AdminUserView(UserView User, AccountStatus Status, DateTimeOffset? LastLoginAt);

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
        var views = users.Select(u => new AdminUserView(
            new UserView(u.Id, u.Phone, u.Email, u.DisplayName, u.Language, u.CountryId is { } c ? codes.GetValueOrDefault(c) : null,
                u.PhoneVerified, u.EmailVerified, u.PreferredPaymentMode, u.CreatedAt),
            u.Status, u.LastLoginAt)).ToList();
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

        return new AdminUserView(await UserView.OfAsync(db, user, cancellationToken), user.Status, user.LastLoginAt);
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

        return new AdminUserView(await UserView.OfAsync(db, user, cancellationToken), user.Status, user.LastLoginAt);
    }
}
