namespace ServNova.SharedKernel;

/// <summary>
/// A business refusal. <see cref="Code"/> is a stable code of the "Erreurs" sheet of the contract
/// (for example <c>VERSION_CONFLICT</c>); it ends up in the <c>code</c> field of the problem+json answer.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string code)
        : this(code, code, innerException: null)
    {
    }

    public DomainException(string code, string message)
        : this(code, message, innerException: null)
    {
    }

    /// <summary>A refusal tied to fields of the input (answered with <c>errors[{field, code}]</c>).</summary>
    public DomainException(string code, IReadOnlyList<FieldError> fieldErrors)
        : this(code, code, innerException: null)
    {
        FieldErrors = fieldErrors;
    }

    /// <summary>Shortcut for <c>VALIDATION_FAILED</c> on one field (field codes of D45).</summary>
    public static DomainException Invalid(string field, string fieldCode = FieldCodes.Invalid) =>
        new("VALIDATION_FAILED", [new FieldError(field, fieldCode)]);

    public IReadOnlyList<FieldError> FieldErrors { get; } = [];

    public DomainException(string code, string message, Exception? innerException)
        : base(message, innerException)
    {
        if (!IsUpperSnakeCase(code))
            throw new ArgumentException("An error code is UPPER_SNAKE_CASE, for example VERSION_CONFLICT.", nameof(code));
        Code = code;
    }

    public string Code { get; }

    private static bool IsUpperSnakeCase(string? value) =>
        !string.IsNullOrEmpty(value)
        && value[0] is >= 'A' and <= 'Z'
        && value.All(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_');
}
