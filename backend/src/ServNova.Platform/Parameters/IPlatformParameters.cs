namespace ServNova.Platform;

/// <summary>Typed read of the platform parameters, with a cache dropped when an admin changes one.</summary>
public interface IPlatformParameters
{
    Task<int> GetIntAsync(string key, CancellationToken cancellationToken = default);

    void Invalidate();
}
