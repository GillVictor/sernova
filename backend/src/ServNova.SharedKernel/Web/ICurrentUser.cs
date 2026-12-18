namespace ServNova.SharedKernel.Web;

/// <summary>
/// The caller of the current request. The access token only carries the identity (D47); status,
/// capabilities and permissions are read from the database with a short cache (D33).
/// </summary>
public interface ICurrentUser
{
    /// <summary>True when a valid access token was presented.</summary>
    bool IsAuthenticated { get; }

    /// <summary>The caller's id; throws <c>UNAUTHENTICATED</c> when there is none.</summary>
    Guid Id { get; }

    /// <summary>The caller's admin permission codes (empty for an ordinary account).</summary>
    Task<IReadOnlySet<string>> GetPermissionsAsync(CancellationToken cancellationToken = default);
}
