using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Domain;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.Admin;

/// <summary>A verification request as the reviewer sees it: the provider's public name and level, the file to open (EP-025).</summary>
public sealed record AdminVerificationView(
    Guid Id, Guid ProviderId, string BusinessName, VerificationLevel Level, VerificationType Type, ValidationState Status, Guid FileId,
    string? RejectionReason, DateTimeOffset RequestedAt, DateTimeOffset? DecidedAt);

public sealed record RejectVerificationRequest(string? Reason);

public sealed class RejectVerificationValidator : AbstractValidator<RejectVerificationRequest>
{
    public RejectVerificationValidator() => RuleFor(r => r.Reason).NotEmpty().MaximumLength(Verification.MaxReasonLength);
}

/// <summary>
/// EP-083 to EP-085 (profiles.verify, lot 8): the queue of verification requests, oldest first, and the decision.
/// Approving raises the provider's level (N2 identity, N3 activity); the provider is told either way.
/// </summary>
[ApiController]
[RequirePermission("profiles.verify")]
[Route(Policies.ApiBase + "/admin/verifications")]
public sealed class AdminVerificationsEndpoint(IAccountsDb db, TimeProvider clock, ICurrentUser current, IActionLog actionLog, INotifier notifier)
    : ControllerBase
{
    [HttpGet]
    public async Task<CursorPage<AdminVerificationView>> Get(ValidationState? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var wanted = status ?? ValidationState.EnAttente;
        var query = db.Verifications.AsNoTracking().Where(v => v.Status == wanted);
        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var after))
                throw DomainException.Invalid("cursor");
            query = wanted == ValidationState.EnAttente ? query.Where(v => v.Id.CompareTo(after) > 0) : query.Where(v => v.Id.CompareTo(after) < 0);
        }

        // The pending queue is served in arrival order; decided requests newest first.
        query = wanted == ValidationState.EnAttente ? query.OrderBy(v => v.Id) : query.OrderByDescending(v => v.Id);
        var rows = await query.Take(take + 1).ToListAsync(cancellationToken);
        var views = await ViewAsync(rows, cancellationToken);
        return CursorPage.From(views, take, v => v.Id.ToString());
    }

    [HttpPost("{id:guid}/approve")]
    public async Task<AdminVerificationView> Approve(Guid id, CancellationToken cancellationToken)
    {
        var verification = await db.Verifications.SingleOrDefaultAsync(v => v.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        verification.Approve(clock, current.Id);
        var profile = await db.ProviderProfiles.SingleOrDefaultAsync(p => p.Id == verification.ProviderId, cancellationToken);
        profile?.RaiseLevel(clock, verification.GrantedLevel);
        actionLog.Record(new ActionRecord(current.Id, "verifications.approve", "verification", verification.Id.ToString(),
            JsonSerializer.Serialize(new { type = verification.Type.ToString(), level = profile?.Level.ToString() })));
        await TellAsync(verification, "verification.approved", new Dictionary<string, string> { ["level"] = (profile?.Level ?? verification.GrantedLevel).ToString() },
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewAsync([verification], cancellationToken))[0];
    }

    [HttpPost("{id:guid}/reject")]
    public async Task<AdminVerificationView> Reject(Guid id, RejectVerificationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var verification = await db.Verifications.SingleOrDefaultAsync(v => v.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        var reason = request.Reason!.Trim();
        verification.Reject(clock, current.Id, reason);
        actionLog.Record(new ActionRecord(current.Id, "verifications.reject", "verification", verification.Id.ToString(),
            JsonSerializer.Serialize(new { type = verification.Type.ToString(), reason })));
        await TellAsync(verification, "verification.rejected", new Dictionary<string, string> { ["reason"] = reason }, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewAsync([verification], cancellationToken))[0];
    }

    private async Task TellAsync(Verification v, string key, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        var language = await db.Users.Where(u => u.Id == v.ProviderId).Select(u => u.Language).SingleOrDefaultAsync(cancellationToken);
        values["type"] = TypeLabel(v.Type);
        notifier.Notify(v.ProviderId, language, NotificationType.ProfilVerifie, key, values);
    }

    private static string TypeLabel(VerificationType type) => type switch
    {
        VerificationType.Identite => "identité",
        VerificationType.Activite => "activité",
        VerificationType.Telephone => "téléphone",
        _ => "document",
    };

    private async Task<List<AdminVerificationView>> ViewAsync(IReadOnlyList<Verification> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(v => v.ProviderId).Distinct().ToList();
        var profiles = await db.ProviderProfiles.AsNoTracking().Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => (p.BusinessName, p.Level), cancellationToken);
        return rows.Select(v =>
        {
            var (name, level) = profiles.GetValueOrDefault(v.ProviderId, (string.Empty, VerificationLevel.N1));
            return new AdminVerificationView(v.Id, v.ProviderId, name, level, v.Type, v.Status, v.FileId, v.RejectionReason, v.CreatedAt, v.DecidedAt);
        }).ToList();
    }
}
