using Microsoft.AspNetCore.Diagnostics;

namespace ServNova.Api.Errors;

/// <summary>
/// Last resort for an unexpected exception: writes it to the logs with its detail (the request's
/// TraceId is in the log scope), then answers 500 problem+json with the code and traceId only.
/// Done explicitly so that it does not depend on what a given ASP.NET Core version logs by itself.
/// </summary>
public sealed partial class UnhandledExceptionHandler(
    ILogger<UnhandledExceptionHandler> logger,
    IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        LogUnhandled(logger, exception, httpContext.Request.Method, httpContext.Request.Path.Value ?? string.Empty);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = { Status = StatusCodes.Status500InternalServerError },
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception on {Method} {Path}")]
    private static partial void LogUnhandled(ILogger logger, Exception exception, string method, string path);
}
