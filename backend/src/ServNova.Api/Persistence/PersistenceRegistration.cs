using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Persistence;
using ServNova.Persistence.Notifications;

namespace ServNova.Api.Persistence;

public static class PersistenceRegistration
{
    /// <summary>
    /// Registers the database context. The connection string (<c>ConnectionStrings__Default</c>) is read when the
    /// context is first used, so the API still starts, and the routes that need no database still answer, without one.
    /// Migrations are never applied here: they run as an explicit deployment step (D36).
    /// </summary>
    public static IServiceCollection AddServNovaPersistence(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<ServNovaDbContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString("Default");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("The connection string ConnectionStrings:Default is not set.");
            options.UseServNovaPostgres(connectionString);
        });
        services.AddScoped<IActionLog, EfActionLog>();
        return services;
    }
}
