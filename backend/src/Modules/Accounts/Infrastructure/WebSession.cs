using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>
/// Web variant of the session (OP-30, D32): with <c>X-Auth-Mode: cookie</c> the refresh token travels in an
/// HttpOnly cookie, never in the body. Against cross-site requests the Origin must be a listed CORS origin
/// and <c>X-Requested-With: servnova-web</c> is required.
/// </summary>
public sealed class WebSession(IConfiguration configuration, TimeProvider clock)
{
    public const string CookieName = "sn_refresh";
    public const string CookiePath = "/api/v1/auth";
    private const int CookieDays = 30;

    private readonly string[] _origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

    public static bool IsCookieMode(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return string.Equals(context.Request.Headers["X-Auth-Mode"], "cookie", StringComparison.OrdinalIgnoreCase);
    }

    public void EnsureAllowed(HttpContext context)
    {
        if (!IsCookieMode(context))
            return;
        var origin = context.Request.Headers.Origin.ToString();
        if (context.Request.Headers["X-Requested-With"] != "servnova-web"
            || origin.Length == 0
            || !_origins.Contains(origin, StringComparer.OrdinalIgnoreCase))
            throw new DomainException("FORBIDDEN");
    }

    public static string RefreshTokenOf(HttpContext context, string? fromBody)
    {
        if (IsCookieMode(context))
            return CookieOf(context) ?? throw new DomainException("TOKEN_REVOKED");
        return string.IsNullOrEmpty(fromBody) ? throw DomainException.Invalid("refreshToken", FieldCodes.Required) : fromBody;
    }

    public static string? CookieOf(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Request.Cookies.TryGetValue(CookieName, out var value) && value.Length > 0 ? value : null;
    }

    /// <summary>The body of the answer: the token pair, or, in cookie mode, the access token alone.</summary>
    public object Answer(HttpContext context, TokenPair pair)
    {
        ArgumentNullException.ThrowIfNull(pair);
        if (!IsCookieMode(context))
            return pair;
        context.Response.Cookies.Append(CookieName, pair.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
            Expires = clock.GetUtcNow().AddDays(CookieDays),
        });
        return new { accessToken = pair.AccessToken, expiresIn = pair.ExpiresIn };
    }

    public static void Forget(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (CookieOf(context) is not null)
            context.Response.Cookies.Delete(CookieName, new CookieOptions { Path = CookiePath, Secure = true, HttpOnly = true, SameSite = SameSiteMode.Strict });
    }
}
