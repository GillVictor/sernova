using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;
using ServNova.SharedKernel;

namespace ServNova.Api.Errors;

/// <summary>
/// Validation at the HTTP boundary (FluentValidation): every action argument that has a validator is
/// checked before the action runs; failures answer 422 <c>VALIDATION_FAILED</c> with
/// <c>errors[{field, code}]</c>. Validators set the field codes of D45 with <c>WithErrorCode</c>.
/// </summary>
public sealed class ValidationFilter(IServiceProvider services) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var errors = new List<FieldError>();
        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
                continue;
            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (services.GetService(validatorType) is not IValidator validator)
                continue;
            var result = await validator.ValidateAsync(new ValidationContext<object>(argument), context.HttpContext.RequestAborted);
            errors.AddRange(result.Errors.Select(e => new FieldError(CamelCase(e.PropertyName), Code(e.ErrorCode))));
        }

        if (errors.Count > 0)
            throw new DomainException("VALIDATION_FAILED", errors.Distinct().ToList());

        await next();
    }

    // FluentValidation's own codes ("NotEmptyValidator") are mapped to the D45 codes.
    private static string Code(string errorCode) => errorCode switch
    {
        "NotEmptyValidator" or "NotNullValidator" => FieldCodes.Required,
        "MaximumLengthValidator" => FieldCodes.TooLong,
        "MinimumLengthValidator" => FieldCodes.TooShort,
        "InclusiveBetweenValidator" or "ExclusiveBetweenValidator" or "GreaterThanValidator"
            or "GreaterThanOrEqualValidator" or "LessThanValidator" or "LessThanOrEqualValidator" => FieldCodes.OutOfRange,
        _ when errorCode.EndsWith("Validator", StringComparison.Ordinal) => FieldCodes.Invalid,
        _ => errorCode,
    };

    private static string CamelCase(string name)
    {
        if (string.IsNullOrEmpty(name))
            return name;
        var parts = name.Split('.');
        return string.Join('.', parts.Select(p => p.Length == 0 ? p : char.ToLowerInvariant(p[0]) + p[1..]));
    }
}
