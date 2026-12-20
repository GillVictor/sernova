using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Persistence;
using ServNova.Persistence.Notifications;
using ServNova.Persistence.Seed;
using ServNova.Platform;

namespace ServNova.Api.Persistence;

public static class PersistenceRegistration
{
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
        // Each module sees its own tables only (D64), all served by the one context of the request.
        services.AddScoped<IAccountsDb>(p => p.GetRequiredService<ServNovaDbContext>());
        services.AddScoped<ServNova.Modules.Catalog.Infrastructure.ICatalogDb>(p => p.GetRequiredService<ServNovaDbContext>());
        services.AddScoped<ServNova.Modules.Notifications.Infrastructure.INotificationsDb>(p => p.GetRequiredService<ServNovaDbContext>());
        services.AddScoped<IPlatformDb>(p => p.GetRequiredService<ServNovaDbContext>());
        services.AddScoped<ServNova.Modules.Matching.Infrastructure.IMatchingDb>(p => p.GetRequiredService<ServNovaDbContext>());
        services.AddScoped<ServNova.Modules.Transactions.Infrastructure.ITransactionsDb>(p => p.GetRequiredService<ServNovaDbContext>());
        services.AddScoped<ServNova.Modules.Payments.Infrastructure.IPaymentsDb>(p => p.GetRequiredService<ServNovaDbContext>());
        services.AddSingleton<IDatabaseErrors, PostgresErrors>();
        services.AddScoped<IActionLog, EfActionLog>();
        services.AddScoped<IActionLogReader, EfActionLogReader>();
        services.AddScoped<ReferenceDataSeeder>();
        services.AddScoped<ServNova.Api.Startup.DemoDataSeeder>();
        return services;
    }
}
