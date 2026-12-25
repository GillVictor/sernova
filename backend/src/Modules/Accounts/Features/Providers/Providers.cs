using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Pagination;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.Providers;

public sealed record ActivateProviderRequest(string BusinessName, Guid? WorkLocationId, CoverageMode? CoverageMode, int? RadiusKm, IReadOnlyList<Guid>? ServiceIds);

public sealed class ActivateProviderValidator : AbstractValidator<ActivateProviderRequest>
{
    public ActivateProviderValidator()
    {
        RuleFor(r => r.BusinessName).NotEmpty().MaximumLength(ProviderProfile.MaxBusinessNameLength);
        RuleFor(r => r.WorkLocationId).NotNull().WithErrorCode(FieldCodes.Required);
        RuleFor(r => r.CoverageMode).NotNull().IsInEnum();
        RuleFor(r => r.ServiceIds).NotEmpty();
    }
}

/// <summary>
/// EP-011: POST /users/me/provider. Activates the provider capacity with 1 to 3 services (D55, D61); the
/// profile is Actif at once (the phone is verified, level N1). The services are written by the Catalog module
/// in the same transaction.
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/users/me/provider")]
public sealed class ActivateProviderEndpoint(
    IAccountsDb db, TimeProvider clock, ICurrentUser current, IProviderServices services, IActionLog actionLog, IReviewDirectory reviews) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(ActivateProviderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = current.Id;
        if (await db.ProviderProfiles.AnyAsync(p => p.Id == userId, cancellationToken))
            throw new DomainException("PROVIDER_ALREADY_ACTIVE");
        if (!await db.Locations.AnyAsync(l => l.Id == request.WorkLocationId, cancellationToken))
            throw new DomainException("LOCATION_REQUIRED", [new FieldError("workLocationId", FieldCodes.Invalid)]);
        await QuarterRule.CheckAsync(db, request.CoverageMode!.Value, request.WorkLocationId, "workLocationId", cancellationToken);

        var profile = new ProviderProfile(clock, userId, request.BusinessName.Trim(), request.WorkLocationId!.Value, request.CoverageMode!.Value, request.RadiusKm);
        db.ProviderProfiles.Add(profile);
        await services.ReplaceAsync(userId, request.ServiceIds!, cancellationToken);
        actionLog.Record(new ActionRecord(userId, "providers.activate", "provider", userId.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, await ProviderViews.OwnerViewAsync(db, services, reviews, profile, cancellationToken));
    }
}

/// <summary>EP-014: GET /providers/me. The whole profile, for its owner.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/providers/me")]
public sealed class GetMyProviderEndpoint(IAccountsDb db, ICurrentUser current, IProviderServices services, IReviewDirectory reviews) : ControllerBase
{
    [HttpGet]
    public async Task<ProviderProfileView> Get(CancellationToken cancellationToken)
    {
        var profile = await db.ProviderProfiles.SingleOrDefaultAsync(p => p.Id == current.Id, cancellationToken)
            ?? throw new DomainException("PROFILE_NOT_FOUND");
        return await ProviderViews.OwnerViewAsync(db, services, reviews, profile, cancellationToken);
    }
}

public sealed record UpdateProviderRequest(
    Patch<string?> BusinessName,
    Patch<string?> Description,
    Patch<string?> PortfolioUrl,
    Patch<string?> VideoUrl,
    Patch<Guid?> WorkLocationId,
    Patch<Guid?> HomeLocationId,
    Patch<ActiveLocation?> ActiveLocation,
    Patch<CoverageMode?> CoverageMode,
    Patch<int?> RadiusKm,
    Patch<string?> WorkLandmark,
    Patch<MobileMoneyOperator?> MobileMoneyOperator,
    Patch<string?> MobileMoneyNumber);

public sealed class UpdateProviderValidator : AbstractValidator<UpdateProviderRequest>
{
    public UpdateProviderValidator()
    {
        When(r => r.BusinessName.IsSet, () => RuleFor(r => r.BusinessName.Value).NotEmpty().MaximumLength(ProviderProfile.MaxBusinessNameLength).OverridePropertyName("businessName"));
        When(r => r.Description.IsSet, () => RuleFor(r => r.Description.Value).MaximumLength(ProviderProfile.MaxDescriptionLength).OverridePropertyName("description"));
        When(r => r.PortfolioUrl.IsSet, () => RuleFor(r => r.PortfolioUrl.Value).MaximumLength(ProviderProfile.MaxUrlLength).Must(BeHttps).WithErrorCode(FieldCodes.Invalid).OverridePropertyName("portfolioUrl"));
        When(r => r.VideoUrl.IsSet, () => RuleFor(r => r.VideoUrl.Value).MaximumLength(ProviderProfile.MaxUrlLength).Must(BeHttps).WithErrorCode(FieldCodes.Invalid).OverridePropertyName("videoUrl"));
        When(r => r.ActiveLocation.IsSet, () => RuleFor(r => r.ActiveLocation.Value).NotNull().IsInEnum().OverridePropertyName("activeLocation"));
        When(r => r.CoverageMode.IsSet, () => RuleFor(r => r.CoverageMode.Value).NotNull().IsInEnum().OverridePropertyName("coverageMode"));
        When(r => r.WorkLandmark.IsSet, () => RuleFor(r => r.WorkLandmark.Value).MaximumLength(ProviderProfile.MaxLandmarkLength).OverridePropertyName("workLandmark"));
        When(r => r.MobileMoneyOperator.IsSet, () => RuleFor(r => r.MobileMoneyOperator.Value).IsInEnum().OverridePropertyName("mobileMoneyOperator"));
        When(r => r.MobileMoneyNumber.IsSet && r.MobileMoneyNumber.Value != null, () => RuleFor(r => r.MobileMoneyNumber.Value)
            .Matches(Infrastructure.Phones.E164()).WithErrorCode(FieldCodes.Invalid).OverridePropertyName("mobileMoneyNumber"));
    }

    private static bool BeHttps(string? url) =>
        url is null || (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps);
}

/// <summary>
/// EP-015: PATCH /providers/me. An optional field sent as null is cleared. The active location must point to
/// a filled address (422 ACTIVE_LOCATION_EMPTY); the radius is required in Rayon mode only (422 RADIUS_REQUIRED).
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/providers/me")]
public sealed class UpdateMyProviderEndpoint(
    IAccountsDb db, TimeProvider clock, ICurrentUser current, IProviderServices services, IActionLog actionLog, IReviewDirectory reviews,
    IMobileOperators operators) : ControllerBase
{
    [HttpPatch]
    public async Task<ProviderProfileView> Patch(UpdateProviderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var profile = await db.ProviderProfiles.SingleOrDefaultAsync(p => p.Id == current.Id, cancellationToken)
            ?? throw new DomainException("PROFILE_NOT_FOUND");
        foreach (var (field, id) in new[] { ("workLocationId", request.WorkLocationId), ("homeLocationId", request.HomeLocationId) })
            if (id.IsSet && id.Value is { } locationId && !await db.Locations.AnyAsync(l => l.Id == locationId, cancellationToken))
                throw DomainException.Invalid(field);

        profile.Update(clock,
            request.BusinessName.IsSet ? SharedKernel.Patch.Of(request.BusinessName.Value!.Trim()) : default,
            Trimmed(request.Description), Trimmed(request.PortfolioUrl), Trimmed(request.VideoUrl),
            request.WorkLocationId, request.HomeLocationId,
            request.ActiveLocation.IsSet ? SharedKernel.Patch.Of(request.ActiveLocation.Value!.Value) : default,
            request.CoverageMode.IsSet ? SharedKernel.Patch.Of(request.CoverageMode.Value!.Value) : default,
            request.RadiusKm, Trimmed(request.WorkLandmark));
        if (request.CoverageMode.IsSet || request.WorkLocationId.IsSet || request.HomeLocationId.IsSet || request.ActiveLocation.IsSet)
            await QuarterRule.CheckAsync(db, profile.CoverageMode, profile.ActiveLocationId,
                profile.ActiveLocation == ActiveLocation.Travail ? "workLocationId" : "homeLocationId", cancellationToken);
        if (request.MobileMoneyOperator.IsSet || request.MobileMoneyNumber.IsSet)
        {
            profile.SetMobileMoney(clock,
                request.MobileMoneyOperator.IsSet ? request.MobileMoneyOperator.Value : profile.MobileMoneyOperator,
                request.MobileMoneyNumber.IsSet ? request.MobileMoneyNumber.Value?.Trim() : profile.MobileMoneyNumber);
            if (profile is { MobileMoneyOperator: { } op, MobileMoneyNumber: { } number })
                await operators.EnsureAsync(op, number, "mobileMoneyOperator", "mobileMoneyNumber", cancellationToken);
        }

        actionLog.Record(new ActionRecord(current.Id, "providers.update", "provider", current.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return await ProviderViews.OwnerViewAsync(db, services, reviews, profile, cancellationToken);
    }

    private static Patch<string?> Trimmed(Patch<string?> value) =>
        value.IsSet ? SharedKernel.Patch.Of<string?>(string.IsNullOrWhiteSpace(value.Value) ? null : value.Value.Trim()) : default;
}

/// <summary>The coverage « Quartier » needs a base that names its quarter (D28, D92): 422 DISTRICT_REQUIRED otherwise.</summary>
public static class QuarterRule
{
    public static async Task CheckAsync(IAccountsDb db, CoverageMode mode, Guid? locationId, string field, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (mode == CoverageMode.Quartier && locationId is { } id && await db.Locations.AnyAsync(l => l.Id == id && l.District == null, cancellationToken))
            throw new DomainException("DISTRICT_REQUIRED", [new FieldError(field, FieldCodes.Invalid)]);
    }
}

/// <summary>Public provider profile (EP-019): district level at most, never the home, never a contact.</summary>
public sealed record PublicProviderView(
    Guid Id, string BusinessName, string? Description, VerificationLevel Level, decimal? Rating, int ReviewCount,
    string? City, string? Quartier, IReadOnlyList<ProviderServiceInfo> Services, IReadOnlyList<object> Offers);

/// <summary>EP-019: GET /providers/{id}. Public. An inactive or unknown profile: 404.</summary>
[ApiController]
[Route(Policies.ApiBase + "/providers")]
public sealed class PublicProviderEndpoint(IAccountsDb db, IProviderServices services, IProviderOffers offers, IReviewDirectory reviews) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<PublicProviderView> Get(Guid id, CancellationToken cancellationToken)
    {
        var profile = await db.ProviderProfiles.SingleOrDefaultAsync(p => p.Id == id && p.Status == ProfileStatus.Actif, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        var location = profile.ActiveLocationId is { } l ? (await ProviderViews.LocationsAsync(db, [l], cancellationToken)).GetValueOrDefault(l) : null;
        // A provider working from home shows the city only (S1-06).
        var quartier = profile.ActiveLocation == ActiveLocation.Domicile ? null : location?.District;
        var rating = (await reviews.RatingsAsync([profile.Id], cancellationToken)).GetValueOrDefault(profile.Id) ?? RatingSummary.None;
        return new PublicProviderView(profile.Id, profile.BusinessName, profile.Description, profile.Level, rating.Rating, rating.Count,
            location?.City, quartier, await services.ListAsync(profile.Id, cancellationToken),
            await offers.PublishedAsync(profile.Id, cancellationToken));
    }
}

/// <summary>EP-020: GET /providers/{id}/reviews. Public: the published reviews the provider received, newest first.</summary>
[ApiController]
[Route(Policies.ApiBase + "/providers")]
public sealed class ProviderReviewsEndpoint(IAccountsDb db, IReviewDirectory reviews) : ControllerBase
{
    [HttpGet("{id:guid}/reviews")]
    public async Task<CursorPage<PublicReview>> Get(Guid id, int? limit, string? cursor, CancellationToken cancellationToken)
    {
        if (!await db.ProviderProfiles.AnyAsync(p => p.Id == id && p.Status == ProfileStatus.Actif, cancellationToken))
            throw new DomainException("NOT_FOUND");
        var take = PageRequest.NormalizeLimit(limit);
        var offset = 0;
        if (cursor is not null && (!Cursor.TryDecode(cursor, out var raw) || !int.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, out offset) || offset < 0))
            throw DomainException.Invalid("cursor");
        var items = await reviews.ReceivedAsync(id, offset, take + 1, cancellationToken);
        var next = items.Count > take ? Cursor.Encode((offset + take).ToString(System.Globalization.CultureInfo.InvariantCulture)) : null;
        return new CursorPage<PublicReview>(items.Take(take).ToList(), next);
    }
}

public sealed record VerificationView(Guid Id, VerificationType Type, ValidationState Status, string? RejectionReason, DateOnly RequestedAt)
{
    public static VerificationView Of(Verification v)
    {
        ArgumentNullException.ThrowIfNull(v);
        return new(v.Id, v.Type, v.Status, v.RejectionReason, DateOnly.FromDateTime(v.CreatedAt.UtcDateTime));
    }
}

public sealed record RequestVerificationRequest(VerificationType? Type, Guid? FileId);

public sealed class RequestVerificationValidator : AbstractValidator<RequestVerificationRequest>
{
    public RequestVerificationValidator()
    {
        // The phone is verified by its SMS code (N1): a document proves the identity (N2) or the activity (N3).
        RuleFor(r => r.Type).NotNull().IsInEnum().Must(t => t is null or VerificationType.Identite or VerificationType.Activite or VerificationType.Autre)
            .WithErrorCode(FieldCodes.NotAllowed);
        RuleFor(r => r.FileId).NotNull().WithErrorCode(FieldCodes.Required);
    }
}

/// <summary>EP-017: POST /providers/me/verifications. One pending request per type (409 VERIFICATION_PENDING); the file is the caller's own.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/providers/me/verifications")]
public sealed class RequestVerificationEndpoint(
    IAccountsDb db, TimeProvider clock, ICurrentUser current, ServNova.Platform.Files.IFileDirectory files, IActionLog actionLog) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(RequestVerificationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = current.Id;
        if (!await db.ProviderProfiles.AnyAsync(p => p.Id == userId, cancellationToken))
            throw new DomainException("PROFILE_NOT_FOUND");
        var file = await files.FindAsync(request.FileId!.Value, cancellationToken);
        if (file is null)
            throw DomainException.Invalid("fileId");
        if (file.OwnerId != userId)
            throw new DomainException("FILE_NOT_OWNED");
        if (await db.Verifications.AnyAsync(v => v.ProviderId == userId && v.Type == request.Type && v.Status == ValidationState.EnAttente, cancellationToken))
            throw new DomainException("VERIFICATION_PENDING");

        var verification = new Verification(clock, userId, request.Type!.Value, file.Id);
        db.Verifications.Add(verification);
        actionLog.Record(new ActionRecord(userId, "providers.request_verification", "verification", verification.Id.ToString(),
            JsonSerializer.Serialize(new { type = verification.Type.ToString() })));
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, VerificationView.Of(verification));
    }
}

/// <summary>EP-018: GET /providers/me/verifications. Newest first.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/providers/me/verifications")]
public sealed class MyVerificationsEndpoint(IAccountsDb db, ICurrentUser current) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<VerificationView>> Get(CancellationToken cancellationToken)
    {
        var userId = current.Id;
        if (!await db.ProviderProfiles.AnyAsync(p => p.Id == userId, cancellationToken))
            throw new DomainException("PROFILE_NOT_FOUND");
        var list = await db.Verifications.Where(v => v.ProviderId == userId).OrderByDescending(v => v.CreatedAt).ToListAsync(cancellationToken);
        return list.Select(VerificationView.Of).ToList();
    }
}

public sealed record ActivateCourierRequest(Guid? LocationId, CoverageMode? CoverageMode, int? RadiusKm);

public sealed class ActivateCourierValidator : AbstractValidator<ActivateCourierRequest>
{
    public ActivateCourierValidator()
    {
        RuleFor(r => r.LocationId).NotNull().WithErrorCode(FieldCodes.Required);
        RuleFor(r => r.CoverageMode).NotNull().IsInEnum();
    }
}

public sealed record CourierProfileView(Guid UserId, ProfileStatus Status, Features.Locations.LocationView? Location, CoverageMode CoverageMode, int? RadiusKm);

/// <summary>EP-124: POST /users/me/courier (D60, D61). Activates the courier capacity; deliveries come with lot 4.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/users/me/courier")]
public sealed class ActivateCourierEndpoint(IAccountsDb db, TimeProvider clock, ICurrentUser current, IActionLog actionLog) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(ActivateCourierRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = current.Id;
        if (await db.CourierProfiles.AnyAsync(p => p.Id == userId, cancellationToken))
            throw new DomainException("COURIER_ALREADY_ACTIVE");
        var location = (await ProviderViews.LocationsAsync(db, [request.LocationId!.Value], cancellationToken)).GetValueOrDefault(request.LocationId.Value)
            ?? throw new DomainException("LOCATION_REQUIRED", [new FieldError("locationId", FieldCodes.Invalid)]);
        await QuarterRule.CheckAsync(db, request.CoverageMode!.Value, location.Id, "locationId", cancellationToken);
        var profile = new CourierProfile(clock, userId, location.Id, request.CoverageMode!.Value, request.RadiusKm);
        db.CourierProfiles.Add(profile);
        actionLog.Record(new ActionRecord(userId, "couriers.activate", "courier", userId.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new CourierProfileView(userId, profile.Status, location, profile.CoverageMode, profile.RadiusKm));
    }
}
