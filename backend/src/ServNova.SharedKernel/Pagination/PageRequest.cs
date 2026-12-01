namespace ServNova.SharedKernel.Pagination;

/// <summary>Contract, "Pagination": <c>limit</c> defaults to 20 and never exceeds 100.</summary>
public static class PageRequest
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 100;

    /// <summary>The limit to apply: the default when none is asked, otherwise kept between 1 and 100.</summary>
    public static int NormalizeLimit(int? asked) =>
        asked is null ? DefaultLimit : Math.Clamp(asked.Value, 1, MaxLimit);
}
