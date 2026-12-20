using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Transactions.Domain;
using ServNova.Modules.Transactions.Infrastructure;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Transactions.Features.Prestations;

/// <summary>
/// A prestation as the supervisor lists it: the summary of EP-065 with both parties' public names (never a phone
/// number), whether it is delivered by ServNova and the state of that delivery.
/// </summary>
public sealed record AdminPrestationView(
    Guid Id, string Reference, PrestationOrigin Origin, string Title, PrestationStatus Status, string? ClientName, string? ProviderName,
    Money? Total, DeliveryState? DeliveryStatus, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>
/// EP-126: GET /admin/prestations (prestations.supervise, F25). Newest first, filtered by status or by reference;
/// the detail, history and evidence are read with EP-066 to EP-068, which accept a supervisor.
/// </summary>
[ApiController]
[RequirePermission(PrestationPermissions.Supervise)]
[Route(Policies.ApiBase + "/admin/prestations")]
public sealed class AdminPrestationsEndpoint(ITransactionsDb db, IUserDirectory users, IProviderDirectory providers) : ControllerBase
{
    [HttpGet]
    public async Task<CursorPage<AdminPrestationView>> Get(PrestationStatus? status, string? q, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        var take = PageRequest.NormalizeLimit(limit);
        var query = db.Prestations.AsNoTracking();
        if (status is { } s)
            query = query.Where(p => p.Status == s);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var text = q.Trim();
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
            query = query.Where(p => p.Reference.ToLower().Contains(text.ToLower()) || p.Title.ToLower().Contains(text.ToLower()));
#pragma warning restore CA1304, CA1311, CA1862
        }

        if (cursor is not null)
        {
            if (!Cursor.TryDecode(cursor, out var payload) || !Guid.TryParse(payload, out var before))
                throw DomainException.Invalid("cursor");
            query = query.Where(p => p.Id.CompareTo(before) < 0);
        }

        var rows = await query.OrderByDescending(p => p.Id).Take(take + 1).ToListAsync(cancellationToken);
        var ids = rows.Select(p => p.Id).ToList();
        var deliveries = await db.Deliveries.AsNoTracking().Where(d => ids.Contains(d.PrestationId))
            .ToDictionaryAsync(d => d.PrestationId, d => d.Status, cancellationToken);
        var clients = await users.CardsAsync(rows.Select(p => p.ClientId).Distinct().ToList(), cancellationToken);
        var sellers = await providers.CardsAsync(rows.Select(p => p.ProviderId).Distinct().ToList(), cancellationToken);
        var views = rows.Select(p =>
        {
            var summary = PrestationViewer.Summary(p, null);
            return new AdminPrestationView(p.Id, p.Reference, summary.Origin, p.Title, p.Status, clients.GetValueOrDefault(p.ClientId)?.DisplayName,
                sellers.GetValueOrDefault(p.ProviderId)?.BusinessName, summary.Total,
                deliveries.TryGetValue(p.Id, out var d) ? d : null, p.CreatedAt, p.ModifiedAt);
        }).ToList();
        return CursorPage.From(views, take, v => v.Id.ToString());
    }
}
