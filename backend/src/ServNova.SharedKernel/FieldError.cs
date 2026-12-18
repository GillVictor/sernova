namespace ServNova.SharedKernel;

/// <summary>One entry of <c>errors[{field, code}]</c> in a validation problem (contract, "Erreurs").</summary>
public sealed record FieldError(string Field, string Code);

/// <summary>Field codes of validation errors (D45).</summary>
public static class FieldCodes
{
    public const string Required = "REQUIRED";
    public const string Invalid = "INVALID";
    public const string TooLong = "TOO_LONG";
    public const string TooShort = "TOO_SHORT";
    public const string OutOfRange = "OUT_OF_RANGE";
    public const string Duplicate = "DUPLICATE";
    public const string NotAllowed = "NOT_ALLOWED";
}
