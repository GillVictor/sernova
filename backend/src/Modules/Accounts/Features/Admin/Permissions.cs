using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.Admin;

public sealed record SetPermissionsRequest(IReadOnlyList<string> Codes);

public sealed class SetPermissionsValidator : AbstractValidator<SetPermissionsRequest>
{
    public SetPermissionsValidator()
    {
        RuleFor(r => r.Codes).NotNull();
        RuleFor(r => r.Codes).Must(c => c is null || c.Distinct(StringComparer.Ordinal).Count() == c.Count).WithErrorCode(FieldCodes.Duplicate);
    }
}

public sealed record PermissionsView(IReadOnlyList<string> Codes);

/// <summary>
/// EP-082: PUT /admin/users/{id}/permissions (permissions.manage). The body is the whole wanted set. The last
/// active holder of permissions.manage cannot lose it (409 LAST_PERMISSION_MANAGER), checked under a lock.
/// </summary>
[ApiController]
[RequirePermission(Permission.PermissionsManage)]
[Route(Policies.ApiBase + "/admin/users")]
public sealed class SetPermissionsEndpoint(IAccountsDb db, ICurrentUser current, PermissionService permissions) : ControllerBase
{
    [HttpPut("{id:guid}/permissions")]
    public async Task<PermissionsView> Put(Guid id, SetPermissionsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.Users.AnyAsync(u => u.Id == id, cancellationToken))
            throw new DomainException("NOT_FOUND");
        var codes = await permissions.ReplaceAsync(current.Id, id, request.Codes, source: null, cancellationToken);
        return new PermissionsView(codes);
    }
}

/// <summary>Replaces a user's permissions (EP-082 and the admin:grant command, D49).</summary>
public sealed class PermissionService(IAccountsDb db, AccountCache cache, IActionLog actionLog)
{
    public async Task<IReadOnlyList<string>> ReplaceAsync(
        Guid? actorId, Guid userId, IReadOnlyCollection<string> codes, string? source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(codes);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Every permission change waits for the previous one: two removals at once cannot empty the set.
        await db.Permissions
            .FromSql($"SELECT * FROM accounts.permissions WHERE code = {Permission.PermissionsManage} FOR UPDATE")
            .ToListAsync(cancellationToken);

        var known = await db.Permissions.ToDictionaryAsync(p => p.Code, StringComparer.Ordinal, cancellationToken);
        var unknown = codes.Where(c => !known.ContainsKey(c)).ToList();
        if (unknown.Count > 0)
            throw new DomainException("UNKNOWN_PERMISSION", [new FieldError("codes", FieldCodes.Invalid)]);

        var held = await db.UserPermissions.Where(p => p.UserId == userId).Include(p => p.Permission).ToListAsync(cancellationToken);
        var heldCodes = held.Select(p => p.Permission!.Code).ToHashSet(StringComparer.Ordinal);
        var added = codes.Where(c => !heldCodes.Contains(c)).Order(StringComparer.Ordinal).ToList();
        var removed = held.Where(p => !codes.Contains(p.Permission!.Code)).ToList();

        if (removed.Any(p => p.Permission!.Code == Permission.PermissionsManage))
        {
            var managerId = known[Permission.PermissionsManage].Id;
            var otherActiveManagers = await db.UserPermissions
                .Where(p => p.PermissionId == managerId && p.UserId != userId)
                .Join(db.Users, p => p.UserId, u => u.Id, (p, u) => u)
                .CountAsync(u => u.Status == AccountStatus.Actif, cancellationToken);
            if (otherActiveManagers == 0)
                throw new DomainException("LAST_PERMISSION_MANAGER");
        }

        if (added.Count > 0 || removed.Count > 0)
        {
            foreach (var code in added)
                db.UserPermissions.Add(new UserPermission(userId, known[code].Id));
            db.UserPermissions.RemoveRange(removed);
            var details = source is null
                ? JsonSerializer.Serialize(new { added, removed = removed.Select(p => p.Permission!.Code).Order(StringComparer.Ordinal) })
                : JsonSerializer.Serialize(new { added, removed = removed.Select(p => p.Permission!.Code).Order(StringComparer.Ordinal), source });
            actionLog.Record(new ActionRecord(actorId, "permissions.update", "user", userId.ToString(), details));
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        cache.Invalidate(userId);
        return codes.Order(StringComparer.Ordinal).ToList();
    }
}
