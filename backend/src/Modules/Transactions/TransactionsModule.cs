using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Modules.Transactions.Features.Deliveries;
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
        services.AddScoped<Features.Messages.UnreadMessages>();
        services.AddScoped<IPrestationOpener, PrestationOpener>();
        services.AddScoped<IFileAccessRule, EvidenceFilesRule>();
        services.AddScoped<IScheduledTask, ExpireUnvalidatedTermsTask>();
        // Replaced by the Payments module (lot 4).
        services.TryAddScoped<ICommissionGate, NoCommissionYet>();
        services.TryAddScoped<IDepositGate, NoDepositYet>();
        services.TryAddScoped<IPaymentPlanner, NoPayments>();
        services.TryAddScoped<IPaymentLedger, NoPayments>();
        services.TryAddScoped<IClosureLedger, NoClosureYet>();
        services.TryAddScoped<IProposalOrigin, NoProposalOrigin>();
        services.AddScoped<IPrestationClosure, PrestationClosure>();
        services.AddScoped<IScheduledTask, AutoValidatePrestationsTask>();
        services.AddScoped<IPrestationDirectory, PrestationDirectory>();
        // Deliveries by ServNova (lot 7, D78).
        services.AddSingleton<DeliveryCodes>();
        services.AddScoped<DeliveryMachine>();
        services.AddScoped<DeliveryViewer>();
        services.AddScoped<CourierAccess>();
        services.AddScoped<IDeliveryGate, DeliveryGate>();
        services.AddScoped<IScheduledTask, ExpireDeliveriesTask>();
        // Live tracking of the courier (D90).
        services.AddScoped<IScheduledTask, PurgeCourierPositionsTask>();
        return services;
    }
}
