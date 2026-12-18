using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Catalog.Infrastructure;
using ServNova.Platform;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Catalog.Features.Services;

public sealed record ReplaceServicesRequest(IReadOnlyList<Guid> ServiceIds);

public sealed class ReplaceServicesValidator : AbstractValidator<ReplaceServicesRequest>
{
    public ReplaceServicesValidator()
    {
        RuleFor(r => r.ServiceIds).NotEmpty();
        RuleFor(r => r.ServiceIds).Must(ids => ids is null || ids.Distinct().Count() == ids.Count).WithErrorCode(FieldCodes.Duplicate);
    }
}

/// <summary>Reads and writes the services of a provider (EP-016; also used by the provider activation, EP-011).</summary>
public sealed class ProviderServiceBook(ICatalogDb db, TimeProvider clock, IPlatformParameters parameters) : IProviderServices
{
    /// <summary>1 to 3 active leaf categories (D55, parameter maxServicesPrestataire).</summary>
    public async Task ReplaceAsync(Guid providerId, IReadOnlyCollection<Guid> serviceIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serviceIds);
        if (serviceIds.Count == 0)
            throw DomainException.Invalid("serviceIds", FieldCodes.Required);
        if (serviceIds.Count > await parameters.GetIntAsync(ParameterKeys.MaxProviderServices, cancellationToken))
            throw new DomainException("SERVICE_LIMIT_EXCEEDED");

        var categories = await db.Categories.Where(c => serviceIds.Contains(c.Id)).ToListAsync(cancellationToken);
        if (categories.Count != serviceIds.Count)
            throw DomainException.Invalid("serviceIds");
        if (categories.Any(c => !c.Active))
            throw new DomainException("CATEGORY_INACTIVE");
        if (await db.Categories.AnyAsync(c => c.ParentId != null && serviceIds.Contains(c.ParentId.Value), cancellationToken))
            throw new DomainException("CATEGORY_NOT_LEAF");

        var current = await db.ProviderServices.Where(s => s.ProviderId == providerId).ToListAsync(cancellationToken);
        db.ProviderServices.RemoveRange(current.Where(s => !serviceIds.Contains(s.CategoryId)));
        foreach (var id in serviceIds.Where(id => current.All(s => s.CategoryId != id)))
            db.ProviderServices.Add(new ProviderService(providerId, id, clock.GetUtcNow()));
    }

    public async Task<IReadOnlyList<ProviderServiceInfo>> ListAsync(Guid providerId, CancellationToken cancellationToken)
    {
        var services = await db.ProviderServices.Where(s => s.ProviderId == providerId).OrderBy(s => s.AddedAt).ToListAsync(cancellationToken);
        var ids = services.Select(s => s.CategoryId).ToList();
        var names = await db.Categories.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var paths = await CategoryTree.PathsAsync(db, ids, cancellationToken);
        return services.Select(s => new ProviderServiceInfo(s.CategoryId, names[s.CategoryId], paths[s.CategoryId])).ToList();
    }
}

/// <summary>EP-016: PUT /providers/me/services. An active provider replaces its services (1 to 3, D55).</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/providers/me/services")]
public sealed class ReplaceServicesEndpoint(ICatalogDb db, ICurrentUser current, IProviderDirectory providers, ProviderServiceBook book) : ControllerBase
{
    [HttpPut]
    public async Task<IReadOnlyList<ProviderServiceInfo>> Put(ReplaceServicesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var provider = await providers.FindAsync(current.Id, cancellationToken) ?? throw new DomainException("PROFILE_NOT_FOUND");
        if (provider.Status != ProfileStatus.Actif)
            throw new DomainException("PROFILE_NOT_ACTIVE");
        await book.ReplaceAsync(current.Id, request.ServiceIds, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return await book.ListAsync(current.Id, cancellationToken);
    }
}
