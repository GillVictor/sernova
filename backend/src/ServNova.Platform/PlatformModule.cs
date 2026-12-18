using Microsoft.Extensions.DependencyInjection;

namespace ServNova.Platform;

public static class PlatformModule
{
    public static IServiceCollection AddPlatformModule(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddScoped<IPlatformParameters, PlatformParameters>();
        return services;
    }
}
