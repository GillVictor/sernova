using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.Auth;

/// <summary>EP-001 body. Capacities other than Client are activated later (EP-011, EP-124).</summary>
public sealed record RegisterRequest(string Phone, string Password, string DisplayName, string Language, string CountryCode, string? Email);

public sealed class RegisterValidator : AbstractValidator<RegisterRequest>
{
    public RegisterValidator()
    {
        RuleFor(r => r.Phone).NotEmpty().Matches(Phones.E164());
        RuleFor(r => r.Password).NotEmpty();
        RuleFor(r => r.DisplayName).DisplayName();
        RuleFor(r => r.Language).Language();
        RuleFor(r => r.CountryCode).NotEmpty().Length(2);
        RuleFor(r => r.Email).Email();
    }
}

/// <summary>EP-001: POST /auth/register. Public. Creates the account (phone not verified) and sends a code.</summary>
[ApiController]
[Route(Policies.ApiBase + "/auth/register")]
[EnableRateLimiting(Policies.StrictRateLimit)]
public sealed class RegisterEndpoint(IAccountsDb db, TimeProvider clock, PasswordHasher hasher, SmsCodes codes, IActionLog actionLog) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(RegisterRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await Phones.CountryOfAsync(db, request.Phone, cancellationToken);
        var countryCode = request.CountryCode.ToUpperInvariant();
        var country = await db.Countries.SingleOrDefaultAsync(c => c.Code == countryCode && c.Active, cancellationToken)
            ?? throw DomainException.Invalid("countryCode");
        PasswordPolicy.Check(request.Password, request.Phone);
        var email = AccountRules.NormalizeEmail(request.Email);
        var displayName = request.DisplayName.Trim();

        var user = await db.Users.SingleOrDefaultAsync(u => u.Phone == request.Phone, cancellationToken);
        if (user is { PhoneVerified: true })
            throw new DomainException("PHONE_ALREADY_USED");
        await AccountRules.EnsureEmailFreeAsync(db, email, user?.Id, cancellationToken);

        var hash = hasher.Hash(request.Password);
        if (user is null)
        {
            user = new User(clock, request.Phone, displayName, request.Language, country.Id, hash, email);
            db.Users.Add(user);
        }
        else
        {
            user.RestartSignup(clock, displayName, request.Language, country.Id, hash, email); // never verified: start again
        }

        actionLog.Record(new ActionRecord(user.Id, "accounts.register", "user", user.Id.ToString()));
        await codes.SendAsync(request.Phone, SmsPurpose.Verification, cancellationToken); // saves the account too
        return StatusCode(StatusCodes.Status201Created, new { userId = user.Id });
    }
}
