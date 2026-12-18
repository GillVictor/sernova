using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServNova.Platform.Files;

namespace ServNova.Platform;

public static class PlatformModule
{
    public static IServiceCollection AddPlatformModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMemoryCache();
        services.AddScoped<IPlatformParameters, PlatformParameters>();
        services.AddOptions<FileSettings>().Bind(configuration.GetSection(FileSettings.Section));
        services.AddSingleton<FileLinks>();
        services.AddScoped<IFileDirectory, FileDirectory>();
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<IFileAccessRule, PublicPhotosRule>();
        services.AddSingleton<IFileAccessRule, VerificationReviewersRule>();
        return services;
    }
}

