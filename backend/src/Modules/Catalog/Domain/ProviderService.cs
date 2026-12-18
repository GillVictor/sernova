namespace ServNova.Modules.Catalog.Domain;

/// <summary>
/// A service declared by a provider: a leaf category of the catalogue (ProfilCategorie, D55). The
/// provider chooses among the categories managed by the administrators and never creates one.
/// </summary>
public sealed class ProviderService
{
    private ProviderService()
    {
    }

    public ProviderService(Guid providerId, Guid categoryId, DateTimeOffset addedAt)
    {
        ProviderId = providerId;
        CategoryId = categoryId;
        AddedAt = addedAt;
    }

    public Guid ProviderId { get; private set; }

    public Guid CategoryId { get; private set; }

    public DateTimeOffset AddedAt { get; private set; }
}
