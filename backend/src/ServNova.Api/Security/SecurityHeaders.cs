namespace ServNova.Api.Security;

/// <summary>
/// Headers of every API answer (OWASP review, lot 9, D82): JSON is never sniffed as HTML nor framed, and the
/// browser runs nothing from it. The OpenAPI page of Development (/swagger) keeps its own scripts. The
/// "Server: Kestrel" banner is removed in Program (AddServerHeader = false).
/// </summary>
public static class SecurityHeaders
{
    public const string ApiPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    public static IApplicationBuilder UseServNovaSecurityHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers["Referrer-Policy"] = "no-referrer";
                if (!context.Request.Path.StartsWithSegments("/swagger", StringComparison.OrdinalIgnoreCase))
                    headers.ContentSecurityPolicy = ApiPolicy;
                return Task.CompletedTask;
            });
            return next(context);
        });
}
