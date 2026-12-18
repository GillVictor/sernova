using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ServNova.Modules.Catalog.Domain;

namespace ServNova.Modules.Catalog.Infrastructure;

/// <summary>The tables of the Catalog module (schema <c>catalog</c>), as only this module sees them (D64).</summary>
public interface ICatalogDb
{
    DbSet<Category> Categories { get; }

    DbSet<AttributeDefinition> AttributeDefinitions { get; }

    DbSet<ProviderService> ProviderServices { get; }

    DbSet<Offer> Offers { get; }

    DbSet<OfferItem> OfferItems { get; }

    DbSet<Slot> Slots { get; }

    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
