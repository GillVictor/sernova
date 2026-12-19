using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ServNova.Modules.Matching.Features.Orders;
using ServNova.Modules.Matching.Features.Requests;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Platform.Scheduling;

namespace ServNova.Modules.Matching;

public static class MatchingModule
{
    public static IServiceCollection AddMatchingModule(this IServiceCollection services)
    {
        services.AddScoped<OrderMachine>();
        services.AddScoped<OrderViewer>();
        services.AddScoped<IScheduledTask, ExpireOrdersTask>();

        // Voie B (lot 6, D77): requests and private proposals.
        services.AddScoped<RequestViewer>();
        services.AddScoped<RequestNotifier>();
        services.AddScoped<RequestAccess>();
        services.AddScoped<IScheduledTask, ExpireRequestsTask>();
        services.RemoveAll<IProposalOrigin>();
        services.AddScoped<IProposalOrigin, ProposalOrigin>();
        return services;
    }
}
