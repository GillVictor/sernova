using Microsoft.Extensions.DependencyInjection;
using ServNova.Modules.Matching.Features.Orders;
using ServNova.Platform.Scheduling;

namespace ServNova.Modules.Matching;

public static class MatchingModule
{
    public static IServiceCollection AddMatchingModule(this IServiceCollection services)
    {
        services.AddScoped<OrderMachine>();
        services.AddScoped<OrderViewer>();
        services.AddScoped<IScheduledTask, ExpireOrdersTask>();
        return services;
    }
}
