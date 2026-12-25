using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Payments.Domain;
using ServNova.Modules.Payments.Infrastructure;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Platform;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Payments.Features;

/// <summary>Schema mandate (EP-060, EP-122). « NonDemande » when the beneficiary never asked for one.</summary>
public sealed record MandateView(
    Guid? Id, MandateStatus Status, MobileMoneyOperator? Operator, string? MaskedNumber, DateTimeOffset? RequestedAt, DateTimeOffset? ApprovedAt,
    DateTimeOffset? ExpiresAt)
{
    public static MandateView None { get; } = new(null, MandateStatus.NonDemande, null, null, null, null, null);

    public static MandateView Of(Mandate? m) =>
        m is null ? None : new(m.Id, m.Status, m.Operator, m.MaskedNumber, m.RequestedAt, m.ApprovedAt, m.ExpiresAt);
}

/// <summary>EP-059 answer (maquette D23): exemptions, mandate, blocking, and the commissions page.</summary>
public sealed record CommissionsOverview(
    int ExemptionsUsed, int ExemptionsTotal, bool Blocked, MandateView Mandate, IReadOnlyList<CommissionView> Items, string? NextCursor);

public sealed record RequestMandateRequest(MobileMoneyOperator? Operator, string? Phone);

public sealed class RequestMandateValidator : AbstractValidator<RequestMandateRequest>
{
    public RequestMandateValidator()
    {
        RuleFor(r => r.Operator).NotNull();
        RuleFor(r => r.Phone).NotEmpty().Must(p => MobileNumbers.Normalize(p) is not null).WithErrorCode(FieldCodes.Invalid);
    }
}

/// <summary>Who may owe commissions: providers (and couriers, lot 7). A plain client gets 403.</summary>
public sealed class Beneficiaries(IProviderDirectory providers, IPaymentsDb db)
{
    public async Task EnsureAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await providers.FindAsync(userId, cancellationToken) is not null)
            return;
        if (await db.Payments.AnyAsync(p => p.BeneficiaryId == userId, cancellationToken))
            return;
        throw new DomainException("FORBIDDEN");
    }

    public async Task<Mandate?> CurrentMandateAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Mandates.AsNoTracking().Where(m => m.BeneficiaryId == userId).OrderByDescending(m => m.CreatedAt).FirstOrDefaultAsync(cancellationToken);
}

/// <summary>
/// EP-059 GET /me/commissions, EP-122 GET /me/mandate and EP-060 POST /me/mandate (D54; maquette D23). The mandate
/// goes to the operator (simulated in V1); its approval arrives later (EP-058).
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/me")]
public sealed class MyCommissionsEndpoint(
    IPaymentsDb db, TimeProvider clock, ICurrentUser current, Beneficiaries beneficiaries, IPlatformParameters parameters, ICommissionGate gate,
    PaymentViewer viewer, IMobileMoneyGateway gateway, IDatabaseErrors errors, IMobileOperators operators) : ControllerBase
{
    [HttpGet("commissions")]
    public async Task<CommissionsOverview> Commissions(CommissionStatus? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var me = current.Id;
        await beneficiaries.EnsureAsync(me, cancellationToken);
        var take = PageRequest.NormalizeLimit(limit);
        var query = db.Commissions.AsNoTracking().Where(c => c.BeneficiaryId == me);
        if (status is { } s)
            query = query.Where(c => c.Status == s);
        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var before))
                throw DomainException.Invalid("cursor");
            query = query.Where(c => c.Id.CompareTo(before) < 0);
        }

        var rows = await query.OrderByDescending(c => c.Id).Take(take + 1).ToListAsync(cancellationToken);
        var last = await viewer.LastCollectionsAsync(rows.Select(c => c.Id).ToList(), cancellationToken);
        var page = CursorPage.From(rows.Select(c => PaymentViewer.Commission(c, last.GetValueOrDefault(c.Id), null)).ToList(), take, v => v.Id.ToString());
        var total = await parameters.GetIntAsync(ParameterKeys.Exemptions, cancellationToken);
        var exempted = await db.Commissions.CountAsync(c => c.BeneficiaryId == me && c.Rank <= total, cancellationToken);
        var mandate = await beneficiaries.CurrentMandateAsync(me, cancellationToken);
        return new CommissionsOverview(exempted, total, await gate.HasUnpaidDueCommissionAsync(me, cancellationToken), MandateView.Of(mandate),
            page.Items, page.NextCursor);
    }

    [HttpGet("mandate")]
    public async Task<MandateView> Mandate(CancellationToken cancellationToken)
    {
        await beneficiaries.EnsureAsync(current.Id, cancellationToken);
        return MandateView.Of(await beneficiaries.CurrentMandateAsync(current.Id, cancellationToken));
    }

    [HttpPost("mandate")]
    [ServNova.Platform.Idempotency.Idempotent]
    public async Task<IActionResult> RequestMandate(RequestMandateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var me = current.Id;
        await beneficiaries.EnsureAsync(me, cancellationToken);
        if (await db.Mandates.AnyAsync(m => m.BeneficiaryId == me && (m.Status == MandateStatus.EnAttenteApprobation || m.Status == MandateStatus.Approuve), cancellationToken))
            throw new DomainException("MANDATE_ALREADY_ACTIVE");
        var phone = MobileNumbers.Normalize(request.Phone) ?? throw DomainException.Invalid("phone");
        await operators.EnsureAsync(request.Operator!.Value, phone, "operator", "phone", cancellationToken);
        var mandate = new Mandate(clock, me, request.Operator!.Value, MobileNumbers.Mask(phone));
        // The whole number goes to the operator only; the platform keeps it masked.
        mandate.Submitted(clock, await gateway.RequestMandateAsync(mandate.Operator, phone, mandate.Id, cancellationToken));
        db.Mandates.Add(mandate);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (errors.IsUniqueViolation(exception))
        {
            throw new DomainException("MANDATE_ALREADY_ACTIVE");
        }

        return StatusCode(StatusCodes.Status202Accepted, MandateView.Of(mandate));
    }
}

/// <summary>EP-123 GET /admin/commissions (payments.supervise): every commission, with its beneficiary's name and last debit.</summary>
[ApiController]
[RequirePermission(PaymentPermissions.Supervise)]
[Route(Policies.ApiBase + "/admin/commissions")]
public sealed class AdminCommissionsEndpoint(IPaymentsDb db, PaymentViewer viewer, IUserDirectory users, IProviderDirectory providers) : ControllerBase
{
    [HttpGet]
    public async Task<CursorPage<CommissionView>> Get(CommissionStatus? status, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var query = db.Commissions.AsNoTracking();
        if (status is { } s)
            query = query.Where(c => c.Status == s);
        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var before))
                throw DomainException.Invalid("cursor");
            query = query.Where(c => c.Id.CompareTo(before) < 0);
        }

        var rows = await query.OrderByDescending(c => c.Id).Take(take + 1).ToListAsync(cancellationToken);
        var last = await viewer.LastCollectionsAsync(rows.Select(c => c.Id).ToList(), cancellationToken);
        var ids = rows.Select(c => c.BeneficiaryId).Distinct().ToList();
        var businesses = await providers.CardsAsync(ids, cancellationToken);
        var people = await users.CardsAsync(ids, cancellationToken);
        var views = rows.Select(c => PaymentViewer.Commission(c, last.GetValueOrDefault(c.Id),
            businesses.GetValueOrDefault(c.BeneficiaryId)?.BusinessName ?? people.GetValueOrDefault(c.BeneficiaryId)?.DisplayName)).ToList();
        return CursorPage.From(views, take, v => v.Id.ToString());
    }
}
