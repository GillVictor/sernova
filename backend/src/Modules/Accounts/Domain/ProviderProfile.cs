using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>
/// ProfilPrestataire (dictionary). Its key is the user's key. Location rules (D04, D05): the active
/// location points to an address that is filled in; the radius is required in Rayon mode only; the
/// home is never shown in public. Services: 1 to 3 (D55).
/// </summary>
public sealed class ProviderProfile : Entity
{
    public const int MaxBusinessNameLength = 80;
    public const int MaxDescriptionLength = 1000;
    public const int MaxUrlLength = 300;
    public const int MaxLandmarkLength = 200;
    public const int MinRadiusKm = 1;
    public const int MaxRadiusKm = 500;

    private readonly List<ProviderService> _services = [];

    private ProviderProfile()
    {
    }

    public ProviderProfile(TimeProvider clock, Guid userId, string businessName, Guid workLocationId, CoverageMode coverageMode, int? radiusKm)
        : base(userId, clock)
    {
        BusinessName = businessName;
        WorkLocationId = workLocationId;
        ActiveLocation = ActiveLocation.Travail;
        SetCoverage(coverageMode, radiusKm);
        Level = VerificationLevel.N1; // the phone is verified before anything else (EP-002)
        Status = ProfileStatus.Actif;
    }

    public Guid UserId => Id;

    public string BusinessName { get; private set; } = null!;

    public string? Description { get; private set; }

    public VerificationLevel Level { get; private set; }

    public string? PortfolioUrl { get; private set; }

    public string? VideoUrl { get; private set; }

    public Guid? WorkLocationId { get; private set; }

    public Guid? HomeLocationId { get; private set; }

    public ActiveLocation ActiveLocation { get; private set; }

    public CoverageMode CoverageMode { get; private set; }

    public int? RadiusKm { get; private set; }

    public string? WorkLandmark { get; private set; }

    public ProfileStatus Status { get; private set; }

    /// <summary>Confirmed operations, for the two exempted commissions (D54).</summary>
    public int ConfirmedOperations { get; private set; }

    public string? MobileMoneyNumber { get; private set; }

    public MobileMoneyOperator? MobileMoneyOperator { get; private set; }

    public IReadOnlyList<ProviderService> Services => _services;

    /// <summary>The location used to be found and on the map.</summary>
    public Guid? ActiveLocationId => ActiveLocation == ActiveLocation.Travail ? WorkLocationId : HomeLocationId;

    public void SetCoverage(CoverageMode mode, int? radiusKm)
    {
        if (mode == CoverageMode.Rayon)
        {
            if (radiusKm is null)
                throw new DomainException("RADIUS_REQUIRED");
            if (radiusKm is < MinRadiusKm or > MaxRadiusKm)
                throw DomainException.Invalid("radiusKm", FieldCodes.OutOfRange);
        }

        CoverageMode = mode;
        RadiusKm = mode == CoverageMode.Rayon ? radiusKm : null;
    }

    public void ReplaceServices(TimeProvider clock, IReadOnlyCollection<Guid> categoryIds, int maxServices)
    {
        if (categoryIds.Count == 0)
            throw DomainException.Invalid("serviceIds", FieldCodes.Required);
        if (categoryIds.Count > maxServices)
            throw new DomainException("SERVICE_LIMIT_EXCEEDED");
        if (categoryIds.Distinct().Count() != categoryIds.Count)
            throw DomainException.Invalid("serviceIds", FieldCodes.Duplicate);

        _services.RemoveAll(s => !categoryIds.Contains(s.CategoryId));
        foreach (var id in categoryIds.Where(id => _services.All(s => s.CategoryId != id)))
            _services.Add(new ProviderService(Id, id));
        Touch(clock);
    }

    public void Update(
        TimeProvider clock,
        Patch<string> businessName,
        Patch<string?> description,
        Patch<string?> portfolioUrl,
        Patch<string?> videoUrl,
        Patch<Guid?> workLocationId,
        Patch<Guid?> homeLocationId,
        Patch<ActiveLocation> activeLocation,
        Patch<CoverageMode> coverageMode,
        Patch<int?> radiusKm,
        Patch<string?> workLandmark)
    {
        if (businessName.IsSet) BusinessName = businessName.Value;
        if (description.IsSet) Description = description.Value;
        if (portfolioUrl.IsSet) PortfolioUrl = portfolioUrl.Value;
        if (videoUrl.IsSet) VideoUrl = videoUrl.Value;
        if (workLocationId.IsSet) WorkLocationId = workLocationId.Value;
        if (homeLocationId.IsSet) HomeLocationId = homeLocationId.Value;
        if (activeLocation.IsSet) ActiveLocation = activeLocation.Value;
        if (workLandmark.IsSet) WorkLandmark = workLandmark.Value;
        if (coverageMode.IsSet || radiusKm.IsSet)
            SetCoverage(coverageMode.IsSet ? coverageMode.Value : CoverageMode, radiusKm.IsSet ? radiusKm.Value : RadiusKm);

        if (ActiveLocationId is null)
            throw new DomainException("ACTIVE_LOCATION_EMPTY");
        Touch(clock);
    }

    public void RaiseLevel(TimeProvider clock, VerificationLevel level)
    {
        if (level > Level)
            Level = level;
        Touch(clock);
    }

    /// <summary>Share of profile fields filled in, 0 to 100 (OP-24).</summary>
    public int Completeness()
    {
        var fields = new object?[] { BusinessName, Description, PortfolioUrl ?? VideoUrl, WorkLocationId, WorkLandmark, _services.Count > 0 ? 1 : null };
        return (int)Math.Round(100.0 * fields.Count(f => f is not null) / fields.Length);
    }
}

/// <summary>A service (leaf category) chosen by a provider (table <c>provider_categories</c>).</summary>
public sealed class ProviderService
{
    private ProviderService()
    {
    }

    public ProviderService(Guid providerId, Guid categoryId)
    {
        ProviderId = providerId;
        CategoryId = categoryId;
    }

    public Guid ProviderId { get; private set; }

    public Guid CategoryId { get; private set; }
}
