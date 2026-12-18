using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>ProfilLivreur (D61): base city and coverage where the courier takes deliveries.</summary>
public sealed class CourierProfile : Entity
{
    private CourierProfile()
    {
    }

    public CourierProfile(TimeProvider clock, Guid userId, Guid locationId, CoverageMode coverageMode, int? radiusKm)
        : base(userId, clock)
    {
        LocationId = locationId;
        if (coverageMode == CoverageMode.Rayon && radiusKm is null)
            throw new DomainException("RADIUS_REQUIRED");
        if (radiusKm is < ProviderProfile.MinRadiusKm or > ProviderProfile.MaxRadiusKm)
            throw DomainException.Invalid("radiusKm", FieldCodes.OutOfRange);
        CoverageMode = coverageMode;
        RadiusKm = coverageMode == CoverageMode.Rayon ? radiusKm : null;
        Status = ProfileStatus.Actif;
    }

    public Guid UserId => Id;

    public Guid LocationId { get; private set; }

    public CoverageMode CoverageMode { get; private set; }

    public int? RadiusKm { get; private set; }

    public ProfileStatus Status { get; private set; }

    public int ConfirmedOperations { get; private set; }

    public string? MobileMoneyNumber { get; private set; }

    public MobileMoneyOperator? MobileMoneyOperator { get; private set; }
}
