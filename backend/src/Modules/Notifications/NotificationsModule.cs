using Microsoft.Extensions.DependencyInjection;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Modules.Notifications.Features;

namespace ServNova.Modules.Notifications;

public static class NotificationsModule
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services)
    {
        services.AddScoped<INotifier, Notifier>();
        return services;
    }
}
