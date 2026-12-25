using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>Localite (dictionary): a city, or a district of a city (D28). Coordinates of its centre.</summary>
public sealed class Location : Entity
{
    public const int MaxNameLength = 80;

    private Location()
    {
    }

    public Location(TimeProvider clock, Guid countryId, string city, string? district, decimal latitude, decimal longitude)
        : base(clock)
    {
        city = city.Trim();
        district = string.IsNullOrWhiteSpace(district) ? null : district.Trim();
        if (city.Length is 0 or > MaxNameLength)
            throw DomainException.Invalid("city");
        if (district is { Length: > MaxNameLength })
            throw DomainException.Invalid("district", FieldCodes.TooLong);
        if (latitude is < -90 or > 90)
            throw DomainException.Invalid("latitude", FieldCodes.OutOfRange);
        if (longitude is < -180 or > 180)
            throw DomainException.Invalid("longitude", FieldCodes.OutOfRange);

        CountryId = countryId;
        City = city;
        District = district;
        Latitude = latitude;
        Longitude = longitude;
        CityKeyValue = CityKey.Of(city);
        DistrictKey = district is null ? null : CityKey.Of(district);
    }

    /// <summary>Follows the reference data when the centre of a place was corrected (D92).</summary>
    public void MoveTo(TimeProvider clock, decimal latitude, decimal longitude)
    {
        if (Latitude == latitude && Longitude == longitude)
            return;
        Latitude = latitude;
        Longitude = longitude;
        Touch(clock);
    }

    public Guid CountryId { get; private set; }

    public Country? Country { get; private set; }

    public string City { get; private set; } = null!;

    public string? District { get; private set; }

    public decimal Latitude { get; private set; }

    public decimal Longitude { get; private set; }

    /// <summary>Normalised city (column <c>city_key</c>), used for uniqueness and search.</summary>
    public string CityKeyValue { get; private set; } = null!;

    /// <summary>Normalised district, for uniqueness and search.</summary>
    public string? DistrictKey { get; private set; }
}
