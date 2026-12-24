using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Modules.Transactions.Features.Prestations;
using ServNova.Modules.Transactions.Infrastructure;
using ServNova.Platform.Files;
using ServNova.Platform.Scheduling;

namespace ServNova.Modules.Transactions;

public static class TransactionsModule
{
    public static IServiceCollection AddTransactionsModule(this IServiceCollection services)
    {
        services.AddScoped<IStatusHistory, StatusHistory>();
        services.AddScoped<PrestationMachine>();
        services.AddScoped<PrestationViewer>();
        services.AddScoped<PrestationReader>();
        services.AddScoped<IPrestationOpener, PrestationOpener>();
        services.AddScoped<IFileAccessRule, EvidenceFilesRule>();
        services.AddScoped<IScheduledTask, ExpireUnvalidatedTermsTask>();
        // Replaced by the Payments module (lot 4) and the deliveries (lot 7).
        services.TryAddScoped<ICommissionGate, NoCommissionYet>();
        services.TryAddScoped<IDepositGate, NoDepositYet>();
        services.TryAddScoped<IDeliveryGate, NoDeliveryYet>();
        services.TryAddScoped<IPaymentPlanner, NoPayments>();
        services.TryAddScoped<IPaymentLedger, NoPayments>();
        services.TryAddScoped<IClosureLedger, NoClosureYet>();
        services.TryAddScoped<IProposalOrigin, NoProposalOrigin>();
        services.AddScoped<IPrestationClosure, PrestationClosure>();
        services.AddScoped<IScheduledTask, AutoValidatePrestationsTask>();
        services.AddScoped<IPrestationDirectory, PrestationDirectory>();
        return services;
    }
}
