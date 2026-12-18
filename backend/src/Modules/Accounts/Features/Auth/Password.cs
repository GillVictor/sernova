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

/// <summary>EP-007: POST /auth/password/forgot. Public. 204 always; a code goes only to an existing, verified account.</summary>
[ApiController]
[Route(Policies.ApiBase + "/auth/password/forgot")]
[EnableRateLimiting(Policies.StrictRateLimit)]
public sealed class ForgotPasswordEndpoint(IAccountsDb db, SmsCodes codes) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(PhoneRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await db.Users.AnyAsync(u => u.Phone == request.Phone && u.PhoneVerified, cancellationToken))
        {
            try
            {
                await codes.SendAsync(request.Phone, SmsPurpose.Reinitialisation, cancellationToken);
            }
            catch (RateLimitedException)
            {
                // The answer never differs between a known and an unknown number.
            }
        }

        return NoContent();
    }
}

public sealed record ResetPasswordRequest(string Phone, string Code, string NewPassword);

public sealed class ResetPasswordValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordValidator()
    {
        RuleFor(r => r.Phone).NotEmpty().Matches(Phones.E164());
        RuleFor(r => r.Code).NotEmpty().Matches("^[0-9]{6}$");
        RuleFor(r => r.NewPassword).NotEmpty();
    }
}

/// <summary>EP-008: POST /auth/password/reset. Public. A valid code sets the new password and revokes every token.</summary>
[ApiController]
[Route(Policies.ApiBase + "/auth/password/reset")]
[EnableRateLimiting(Policies.StrictRateLimit)]
public sealed class ResetPasswordEndpoint(
    IAccountsDb db, TimeProvider clock, SmsCodes codes, PasswordHasher hasher, TokenService tokens, IActionLog actionLog) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        PasswordPolicy.Check(request.NewPassword, request.Phone, "newPassword");
        var user = await db.Users.SingleOrDefaultAsync(u => u.Phone == request.Phone && u.PhoneVerified, cancellationToken)
            ?? throw new DomainException("CODE_EXPIRED");
        await codes.ConsumeAsync(request.Phone, SmsPurpose.Reinitialisation, request.Code, cancellationToken);

        user.ChangePassword(clock, hasher.Hash(request.NewPassword));
        await tokens.RevokeAllAsync(user.Id, cancellationToken);
        actionLog.Record(new ActionRecord(user.Id, "accounts.password_reset", "user", user.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
