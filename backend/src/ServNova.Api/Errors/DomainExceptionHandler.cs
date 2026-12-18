using Microsoft.AspNetCore.Diagnostics;
using ServNova.SharedKernel;

namespace ServNova.Api.Errors;

/// <summary>
/// Turns a <see cref="DomainException"/> into the contract's problem+json: status and title from the
/// catalogue of codes (D42), <c>code</c>, and <c>errors[{field, code}]</c> for validation refusals.
/// </summary>
public sealed class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // Two transitions of the same object at once: the second write finds another version (contract, "Concurrence").
        if (exception is Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
            exception = new DomainException("VERSION_CONFLICT");
        if (exception is not DomainException domain)
            return false;

        var entry = ErrorCatalog.Get(domain.Code);
        httpContext.Response.StatusCode = entry.Status;
        if (domain is RateLimitedException limited)
            httpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(limited.RetryAfter.TotalSeconds))
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
        var context = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = { Status = entry.Status, Title = entry.Title },
        };
        context.ProblemDetails.Extensions["code"] = entry.Code;
        if (domain.FieldErrors.Count > 0)
            context.ProblemDetails.Extensions["errors"] = domain.FieldErrors
                .Select(e => new { field = e.Field, code = e.Code })
                .ToArray();
        return await problemDetails.TryWriteAsync(context);
    }
}
