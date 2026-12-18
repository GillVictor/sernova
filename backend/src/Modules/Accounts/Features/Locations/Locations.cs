using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Platform;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.Locations;

/// <summary>Schema <c>location</c>: never the coordinates.</summary>
public sealed record LocationView(Guid Id, string City, string? District, string CountryCode);

/// <summary>
/// EP-023: GET /locations. Public. Without <c>q</c>: cities only, by name. With <c>q</c> (normalised like the
/// city key): cities and districts whose key starts with q, then contains q, then by name (S1-T2 point 4).
/// </summary>
[ApiController]
[Route(Policies.ApiBase + "/locations")]
public sealed class SearchLocationsEndpoint(IAccountsDb db) : ControllerBase
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 100;

    [HttpGet]
    public async Task<IReadOnlyList<LocationView>> Get(string? countryCode, string? q, int? limit, CancellationToken cancellationToken)
    {
        var take = limit ?? DefaultLimit;
        if (take is < 1 or > MaxLimit)
            throw DomainException.Invalid("limit", FieldCodes.OutOfRange);

        var query = db.Locations.Where(l => l.Country!.Active);
        if (!string.IsNullOrWhiteSpace(countryCode))
        {
            var code = countryCode.Trim().ToUpperInvariant();
            query = query.Where(l => l.Country!.Code == code);
        }

        string? key = null;
        if (!string.IsNullOrWhiteSpace(q) && q.Any(char.IsLetterOrDigit))
            key = CityKey.Of(q);

        if (key is null)
        {
            return await query.Where(l => l.District == null)
                .OrderBy(l => l.City)
                .Take(take)
                .Select(l => new LocationView(l.Id, l.City, l.District, l.Country!.Code))
                .ToListAsync(cancellationToken);
        }

        return await query
            .Where(l => l.CityKeyValue.Contains(key) || (l.DistrictKey != null && l.DistrictKey.Contains(key)))
            .OrderBy(l => l.CityKeyValue.StartsWith(key) || (l.DistrictKey != null && l.DistrictKey.StartsWith(key)) ? 0 : 1)
            .ThenBy(l => l.City)
            .ThenBy(l => l.District)
            .Take(take)
            .Select(l => new LocationView(l.Id, l.City, l.District, l.Country!.Code))
            .ToListAsync(cancellationToken);
    }
}

public sealed record CreateLocationRequest(string CountryCode, string City, string? District, decimal? Latitude, decimal? Longitude);

public sealed class CreateLocationValidator : AbstractValidator<CreateLocationRequest>
{
    public CreateLocationValidator()
    {
        RuleFor(r => r.CountryCode).NotEmpty().Length(2);
        RuleFor(r => r.City).NotEmpty().MaximumLength(Location.MaxNameLength).Must(c => c is null || c.Any(char.IsLetterOrDigit));
        RuleFor(r => r.District).MaximumLength(Location.MaxNameLength);
        RuleFor(r => r.Latitude).NotNull().InclusiveBetween(-90, 90);
        RuleFor(r => r.Longitude).NotNull().InclusiveBetween(-180, 180);
    }
}

/// <summary>EP-092: POST /admin/locations (locations.manage). No update or delete route in V1.</summary>
[ApiController]
[RequirePermission("locations.manage")]
[Route(Policies.ApiBase + "/admin/locations")]
public sealed class CreateLocationEndpoint(IAccountsDb db, TimeProvider clock, ICurrentUser current, IActionLog actionLog, IDatabaseErrors errors) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(CreateLocationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var code = request.CountryCode.ToUpperInvariant();
        var country = await db.Countries.SingleOrDefaultAsync(c => c.Code == code && c.Active, cancellationToken)
            ?? throw DomainException.Invalid("countryCode");
        var location = new Location(clock, country.Id, request.City, request.District, request.Latitude!.Value, request.Longitude!.Value);
        if (await db.Locations.AnyAsync(l => l.CountryId == country.Id && l.CityKeyValue == location.CityKeyValue && l.DistrictKey == location.DistrictKey, cancellationToken))
            throw new DomainException("DUPLICATE_LOCATION");

        db.Locations.Add(location);
        actionLog.Record(new ActionRecord(current.Id, "locations.create", "location", location.Id.ToString(),
            JsonSerializer.Serialize(new { location.City, location.District, countryCode = code })));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (errors.IsUniqueViolation(e))
        {
            throw new DomainException("DUPLICATE_LOCATION"); // created at the same time by someone else
        }

        return StatusCode(StatusCodes.Status201Created, new LocationView(location.Id, location.City, location.District, code));
    }
}
