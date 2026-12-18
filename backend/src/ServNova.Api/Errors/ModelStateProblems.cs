using Microsoft.AspNetCore.Mvc;
using ServNova.SharedKernel;

namespace ServNova.Api.Errors;

/// <summary>
/// A body that cannot be read (malformed JSON, wrong type, missing required field) gets the same answer as a
/// validation refusal: 422 VALIDATION_FAILED with one entry per field (D45), never ASP.NET's own 400 format.
/// </summary>
public static class ModelStateProblems
{
    public static IActionResult Create(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var errors = context.ModelState
            .Where(e => e.Value is { Errors.Count: > 0 })
            .Select(e => new FieldError(FieldName(e.Key), e.Value!.Errors.Any(x => x.ErrorMessage.Contains("required", StringComparison.OrdinalIgnoreCase))
                ? FieldCodes.Required
                : FieldCodes.Invalid))
            .Distinct()
            .ToList();
        throw new DomainException("VALIDATION_FAILED", errors);
    }

    private static string FieldName(string key)
    {
        if (key.StartsWith("$.", StringComparison.Ordinal))
            key = key[2..];
        if (key.Length == 0 || key == "$" || key.Equals("request", StringComparison.OrdinalIgnoreCase))
            return "body";
        var parts = key.Split('.');
        return string.Join('.', parts.Select(p => p.Length == 0 ? p : char.ToLowerInvariant(p[0]) + p[1..]));
    }
}
