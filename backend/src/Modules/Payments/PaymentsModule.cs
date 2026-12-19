using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ServNova.Modules.Payments.Features;
using ServNova.Modules.Payments.Infrastructure;
using ServNova.Modules.Transactions.Contracts;
using ServNova.Platform.Scheduling;

namespace ServNova.Modules.Payments;

/// <summary>
/// Règlement direct and commission (D53, D54): payments, commissions, mandates, debits, operator callbacks. Replaces
/// the placeholders of the Transactions module (deposit and commission gates, payment planner and ledger).
/// </summary>
public static class PaymentsModule
{
    public static IServiceCollection AddPaymentsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("Payments");
        services.AddOptions<PaymentsSettings>().Bind(section);
        services.AddScoped<PaymentViewer>();
        services.AddScoped<PaymentMachine>();
        services.AddScoped<Beneficiaries>();
        services.AddScoped<OperatorEvents>();
        Replace<IPaymentPlanner, PaymentPlanner>(services);
        Replace<IPaymentLedger, PaymentLedger>(services);
        Replace<IDepositGate, DepositGate>(services);
        Replace<ICommissionGate, CommissionGate>(services);
        services.AddScoped<IScheduledTask, CollectCommissionsTask>();

        // Closing of the prestation (lot 5, D76): disputes, decisions, cross reviews.
        services.AddScoped<DisputeViewer>();
        services.AddScoped<DisputeRules>();
        services.AddScoped<ReviewRules>();
        services.AddScoped<ServNova.Platform.Files.IFileAccessRule, DisputeFilesRule>();
        Replace<IClosureLedger, ClosureLedger>(services);
        Replace<ServNova.Modules.Accounts.Contracts.IReviewDirectory, ReviewDirectory>(services);

        // V1: the operator is simulated (EP-060); a real operator would come with its own gateway.
        var settings = section.Get<PaymentsSettings>() ?? new PaymentsSettings();
        services.TryAddSingleton<IMobileMoneyGateway, SimulatedMobileMoneyGateway>();
        if (settings.IsSimulated)
            services.AddScoped<IScheduledTask, SimulatedOperatorTask>();
        return services;
    }

    private static void Replace<TService, TImplementation>(IServiceCollection services)
        where TService : class
        where TImplementation : class, TService
    {
        services.RemoveAll<TService>();
        services.AddScoped<TService, TImplementation>();
    }
}
