namespace ServNova.SharedKernel;

/// <summary>
/// A PATCH field (contract, "PATCH et null"): absent (<c>default</c>) = unchanged; present = new value, null included.
/// </summary>
public readonly record struct Patch<T>(bool IsSet, T Value);

public static class Patch
{
    public static Patch<T> Of<T>(T value) => new(true, value);
}
