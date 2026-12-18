using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.Auth;

public sealed record VerifyPhoneRequest(string Phone, string Code);

public sealed class VerifyPhoneValidator : AbstractValidator<VerifyPhoneRequest>
{
    public VerifyPhoneValidator()
    {
        RuleFor(r => r.Phone).NotEmpty().Matches(Phones.E164());
        RuleFor(r => r.Code).NotEmpty().Matches("^[0-9]{6}$");
    }
}

/// <summary>EP-002: POST /auth/verify-phone. Public. A right code verifies the number (N0 to N1) and opens a session.</summary>
[ApiController]
[Route(Policies.ApiBase + "/auth/verify-phone")]
[EnableRateLimiting(Policies.StrictRateLimit)]
public sealed class VerifyPhoneEndpoint(IAccountsDb db, TimeProvider clock, SmsCodes codes, TokenService tokens, IActionLog actionLog) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<TokenPair>> Post(VerifyPhoneRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Phone == request.Phone, cancellationToken);
        if (user is null || user.PhoneVerified)
            throw new DomainException("CODE_EXPIRED"); // no live code for this number: reveals nothing more
        await codes.ConsumeAsync(request.Phone, SmsPurpose.Verification, request.Code, cancellationToken);

        user.VerifyPhone(clock);
        user.LoggedIn(clock);
        var pair = tokens.Issue(user);
        actionLog.Record(new ActionRecord(user.Id, "accounts.verify_phone", "user", user.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return pair;
    }
}

public sealed record PhoneRequest(string Phone);

public sealed class PhoneRequestValidator : AbstractValidator<PhoneRequest>
{
    public PhoneRequestValidator() => RuleFor(r => r.Phone).NotEmpty().Matches(Phones.E164());
}

/// <summary>EP-003: POST /auth/resend-code. Public. 204 in every case (unknown number included), within the limits.</summary>
[ApiController]
[Route(Policies.ApiBase + "/auth/resend-code")]
[EnableRateLimiting(Policies.StrictRateLimit)]
public sealed class ResendCodeEndpoint(IAccountsDb db, SmsCodes codes) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(PhoneRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await db.Users.AnyAsync(u => u.Phone == request.Phone && !u.PhoneVerified, cancellationToken))
            await codes.SendAsync(request.Phone, SmsPurpose.Verification, cancellationToken);
        return NoContent();
    }
}
