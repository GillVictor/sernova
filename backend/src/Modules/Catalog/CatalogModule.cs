using Microsoft.Extensions.DependencyInjection;
using ServNova.Modules.Catalog.Features.Categories;
using ServNova.Modules.Catalog.Features.Offers;
using ServNova.Modules.Catalog.Features.Services;
using ServNova.Modules.Catalog.Infrastructure;

namespace ServNova.Modules.Catalog;

public static class CatalogModule
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddScoped<CategoryTree>();
        services.AddScoped<ProviderServiceBook>();
        services.AddScoped<ServNova.Modules.Accounts.Contracts.IProviderServices>(p => p.GetRequiredService<ProviderServiceBook>());
        services.AddScoped<OfferRules>();
        services.AddSingleton<OfferPhotos>();
        services.AddScoped<OfferAvailability>();
        services.AddScoped<ServNova.Modules.Accounts.Contracts.IProviderOffers, ProviderOfferList>();
        services.AddScoped<ICategoryUsage, OfferCategoryUsage>();
        services.AddScoped<Contracts.IOrderableOffers, OrderableOffers>();
        services.AddScoped<Contracts.ISlotBook, SlotBook>();
        services.AddScoped<Contracts.IRequestAudience, Features.Services.RequestAudience>();
        return services;
    }
}
