using System.Globalization;
using Serilog;
using Serilog.Context;
using Serilog.Events;
using ServNova.Api.Observability;

namespace ServNova.Api.Logging;

/// <summary>
/// Structured logging (Serilog). Every line of a request carries its <c>TraceId</c>, the same value
/// the error answers return. Levels and sinks can be changed through the "Serilog" configuration
/// section (environment variables such as <c>Serilog__MinimumLevel__Default=Warning</c>).
/// </summary>
public static class LoggingSetup
{
    private const string HealthPath = "/api/v1/health";

    public static WebApplicationBuilder AddServNovaLogging(this WebApplicationBuilder builder)
    {
        builder.Host.UseSerilog((context, services, logger) => logger
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .ReadFrom.Configuration(context.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .WriteTo.Console(
                outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {TraceId} {Message:lj}{NewLine}{Exception}",
                formatProvider: CultureInfo.InvariantCulture), // same log format whatever the server locale (CA1305)
            // Keep one logger per host instead of replacing Serilog's static Log.Logger: hosts that live
            // side by side (the tests) must not write into each other's sinks.
            preserveStaticLogger: true);
        return builder;
    }

    /// <summary>Must be the first middleware, so that errors handled further down are logged with the TraceId.</summary>
    public static WebApplication UseServNovaRequestLogging(this WebApplication app)
    {
        app.Use(async (http, next) =>
        {
            using (LogContext.PushProperty("TraceId", TraceIds.Of(http)))
            {
                await next();
            }
        });

        app.UseSerilogRequestLogging(options =>
        {
            // By default the request line goes to the static Log.Logger, which we no longer replace.
            options.Logger = app.Services.GetRequiredService<Serilog.ILogger>();
            options.GetLevel = (http, _, exception) =>
                exception is not null || http.Response.StatusCode >= StatusCodes.Status500InternalServerError
                    ? LogEventLevel.Error
                    // Monitoring probes would flood the logs.
                    : http.Request.Path.StartsWithSegments(HealthPath)
                        ? LogEventLevel.Verbose
                        : LogEventLevel.Information;
            // Secrets passed in a path (signed file link EP-114, device token EP-013) never reach the logs.
            options.GetMessageTemplateProperties = (http, requestPath, elapsedMs, statusCode) =>
            [
                new LogEventProperty("RequestMethod", new ScalarValue(http.Request.Method)),
                new LogEventProperty("RequestPath", new ScalarValue(MaskSecrets(requestPath))),
                new LogEventProperty("StatusCode", new ScalarValue(statusCode)),
                new LogEventProperty("Elapsed", new ScalarValue(elapsedMs)),
            ];
        });
        return app;
    }

    private static readonly string[] SecretPathPrefixes = ["/api/v1/files/content/", "/api/v1/users/me/devices/"];

    public static string MaskSecrets(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        foreach (var prefix in SecretPathPrefixes)
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && path.Length > prefix.Length)
                return prefix + "***";
        return path;
    }
}
