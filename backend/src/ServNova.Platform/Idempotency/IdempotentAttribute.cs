using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Platform.Idempotency;

/// <summary>
/// Marks a creation route whose <c>Idempotency-Key</c> header is required (contract, "Idempotence"). Only a
/// successful answer is kept: a refused request can be sent again with the same key once corrected.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IdempotentAttribute : Attribute, IAsyncActionFilter
{
    public const string Header = "Idempotency-Key";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var key = context.HttpContext.Request.Headers[Header].ToString().Trim();
        if (key.Length == 0)
            throw DomainException.Invalid(Header, FieldCodes.Required);
        if (key.Length > IdempotencyRecord.MaxKeyLength)
            throw DomainException.Invalid(Header, FieldCodes.TooLong);

        var services = context.HttpContext.RequestServices;
        var db = services.GetRequiredService<IPlatformDb>();
        var clock = services.GetRequiredService<TimeProvider>();
        var userId = services.GetRequiredService<ICurrentUser>().Id;
        var json = services.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
        var hash = Hash(context, json);

        var since = clock.GetUtcNow() - IdempotencyRecord.Lifetime;
        var previous = await db.IdempotencyRecords.AsNoTracking()
            .Where(r => r.UserId == userId && r.Key == key && r.CreatedAt > since)
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
        if (previous is not null)
        {
            if (previous.RequestHash != hash)
                throw new DomainException("IDEMPOTENCY_KEY_REUSED");
            context.Result = new ContentResult { StatusCode = previous.StatusCode, Content = previous.ResponseBody, ContentType = "application/json" };
            return;
        }

        var executed = await next();
        if (executed.Exception is not null || executed.Result is not ObjectResult { StatusCode: >= 200 and < 300 } result)
            return;

        // An expired record with the same key is replaced by the new answer.
        await db.IdempotencyRecords.Where(r => r.UserId == userId && r.Key == key).ExecuteDeleteAsync(context.HttpContext.RequestAborted);
        db.IdempotencyRecords.Add(new IdempotencyRecord(clock, userId, key, hash, result.StatusCode.Value,
            JsonSerializer.Serialize(result.Value, result.Value?.GetType() ?? typeof(object), json)));
        await db.SaveChangesAsync(context.HttpContext.RequestAborted);
    }

    private static string Hash(ActionExecutingContext context, JsonSerializerOptions json)
    {
        var arguments = context.ActionArguments.Where(a => a.Value is not CancellationToken).OrderBy(a => a.Key, StringComparer.Ordinal)
            .ToDictionary(a => a.Key, a => a.Value);
        var text = context.HttpContext.Request.Method + " " + context.HttpContext.Request.Path + " " + JsonSerializer.Serialize(arguments, json);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
