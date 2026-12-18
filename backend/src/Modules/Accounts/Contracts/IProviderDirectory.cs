using ServNova.Modules.Accounts.Domain;

namespace ServNova.Modules.Accounts.Contracts;

/// <summary>What another module may know of a provider (public interface of Accounts, architecture rules).</summary>
public sealed record ProviderInfo(Guid UserId, ProfileStatus Status, VerificationLevel Level);

public interface IProviderDirectory
{
    Task<ProviderInfo?> FindAsync(Guid userId, CancellationToken cancellationToken = default);
}
