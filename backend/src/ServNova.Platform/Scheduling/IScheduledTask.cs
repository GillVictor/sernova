namespace ServNova.Platform.Scheduling;

/// <summary>
/// A task of the "Tâches planifiées" sheet (state machine, section 7): run regularly by the API, in its own
/// scope. A task reads its delays from the platform parameters and is safe to run twice (it only moves what
/// is due, through the state machine).
/// </summary>
public interface IScheduledTask
{
    /// <summary>Stable name, for the logs.</summary>
    string Name { get; }

    /// <summary>Applies what is due now; returns how many objects changed.</summary>
    Task<int> RunAsync(CancellationToken cancellationToken);
}
