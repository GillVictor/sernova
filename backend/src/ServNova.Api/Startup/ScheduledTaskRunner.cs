using ServNova.Platform.Scheduling;

namespace ServNova.Api.Startup;

/// <summary>
/// Runs the scheduled tasks of the modules (state machine, section 7) every <c>ScheduledTasks:IntervalSeconds</c>
/// (60 by default), each in its own scope. A failing task is logged and tried again at the next tick; the others
/// still run. Off with <c>ScheduledTasks:Enabled=false</c> (the tests run the tasks themselves).
/// </summary>
public sealed partial class ScheduledTaskRunner(IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider clock, ILogger<ScheduledTaskRunner> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("ScheduledTasks:Enabled", true))
            return;
        var interval = TimeSpan.FromSeconds(Math.Max(5, configuration.GetValue("ScheduledTasks:IntervalSeconds", 60)));
        using var timer = new PeriodicTimer(interval, clock);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        // Each task gets its own scope (its own unit of work): the n-th registration is resolved in a fresh scope.
        int count;
        try
        {
            await using var probe = scopes.CreateAsyncScope();
            count = probe.ServiceProvider.GetServices<IScheduledTask>().Count();
        }
#pragma warning disable CA1031 // a missing configuration (e.g. no database) must not stop the host; it is logged
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(exception, "*");
            return;
        }

        for (var index = 0; index < count; index++)
        {
            var name = $"#{index}";
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var task = scope.ServiceProvider.GetServices<IScheduledTask>().ElementAt(index);
                name = task.Name;
                var changed = await task.RunAsync(cancellationToken);
                if (changed > 0)
                    LogRan(name, changed);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // one failing task must not stop the others; it runs again at the next tick
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogFailed(exception, name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Scheduled task {Task}: {Changed} object(s) changed")]
    private partial void LogRan(string task, int changed);

    [LoggerMessage(Level = LogLevel.Error, Message = "Scheduled task {Task} failed; it runs again at the next tick")]
    private partial void LogFailed(Exception exception, string task);
}
