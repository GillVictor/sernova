using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.Auth;

/// <summary>EP-005 and EP-006 body. In the web variant the token comes from the cookie and the body may be empty.</summary>
public sealed record RefreshRequest(string? RefreshToken);

/// <summary>EP-005: POST /auth/refresh. Public. Rotation; a reused token revokes its family. Every 401 is final.</summary>
[ApiController]
[Route(Policies.ApiBase + "/auth/refresh")]
[EnableRateLimiting(Policies.StrictRateLimit)]
public sealed class RefreshEndpoint(TokenService tokens, WebSession webSession) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post([FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] RefreshRequest? request, CancellationToken cancellationToken)
    {
        webSession.EnsureAllowed(HttpContext);
        var token = WebSession.RefreshTokenOf(HttpContext, request?.RefreshToken);
        var pair = await tokens.RefreshAsync(token, cancellationToken);
        return Ok(webSession.Answer(HttpContext, pair));
    }
}

/// <summary>EP-006: POST /auth/logout. Authenticated. Revokes the family of the token; 204 even for an unknown token.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/auth/logout")]
public sealed class LogoutEndpoint(IAccountsDb db, TokenService tokens, ICurrentUser user, IActionLog actionLog) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post([FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] RefreshRequest? request, CancellationToken cancellationToken)
    {
        var token = request?.RefreshToken ?? WebSession.CookieOf(HttpContext);
        if (string.IsNullOrEmpty(token))
            throw DomainException.Invalid("refreshToken", FieldCodes.Required);
        await tokens.RevokeFamilyOfAsync(token, cancellationToken);
        actionLog.Record(new ActionRecord(user.Id, "accounts.logout", "user", user.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        WebSession.Forget(HttpContext);
        return NoContent();
    }
}
