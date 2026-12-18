using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.Auth;

public sealed record LoginRequest(string Phone, string Password);

public sealed class LoginValidator : AbstractValidator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(r => r.Phone).NotEmpty();
        RuleFor(r => r.Password).NotEmpty().MaximumLength(PasswordPolicy.MaxLength);
    }
}

/// <summary>
/// EP-004: POST /auth/login. Public. Order of checks (S1-T3 point 6): attempts limit, credentials, then the
/// account state. An unknown number and a wrong password get the same answer after the same work.
/// </summary>
[ApiController]
[Route(Policies.ApiBase + "/auth/login")]
[EnableRateLimiting(Policies.StrictRateLimit)]
public sealed class LoginEndpoint(
    IAccountsDb db,
    TimeProvider clock,
    PasswordHasher hasher,
    TokenService tokens,
    PhoneRateLimiter limiter,
    IActionLog actionLog,
    WebSession webSession,
    IOptions<AuthSettings> options) : ControllerBase
{
    private const string Bucket = "login";

    [HttpPost]
    public async Task<IActionResult> Post(LoginRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        webSession.EnsureAllowed(HttpContext);
        var settings = options.Value;
        limiter.EnsureAllowed(Bucket, request.Phone, settings.LoginFailuresPerPhone, TimeSpan.FromMinutes(settings.LoginWindowMinutes));

        var user = await db.Users.SingleOrDefaultAsync(u => u.Phone == request.Phone, cancellationToken);
        var needsRehash = false;
        if (user is null)
            hasher.VerifyDummy(request.Password);
        if (user is null || !hasher.Verify(request.Password, user.PasswordHash, out needsRehash))
        {
            limiter.Hit(Bucket, request.Phone);
            if (user is not null)
            {
                actionLog.Record(new ActionRecord(user.Id, "accounts.login_failed", "user", user.Id.ToString()));
                await db.SaveChangesAsync(cancellationToken);
            }

            throw new DomainException("INVALID_CREDENTIALS");
        }

        if (user.Status == AccountStatus.Suspendu)
            throw new DomainException("ACCOUNT_SUSPENDED");
        if (!user.PhoneVerified)
            throw new DomainException("PHONE_NOT_VERIFIED");

        limiter.Reset(Bucket, request.Phone);
        if (needsRehash)
            user.ChangePassword(clock, hasher.Hash(request.Password));
        user.LoggedIn(clock);
        var pair = tokens.Issue(user);
        actionLog.Record(new ActionRecord(user.Id, "accounts.login", "user", user.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return Ok(webSession.Answer(HttpContext, pair));
    }
}
