using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ServNova.SharedKernel;

namespace ServNova.Platform;

/// <summary>Typed access to the parameters, cached until an administrator changes one (S1-T9).</summary>
public sealed class PlatformParameters(IPlatformDb db, IMemoryCache cache) : IPlatformParameters
{
    private const string CacheKey = "platform:parameters";

    public async Task<int> GetIntAsync(string key, CancellationToken cancellationToken = default)
    {
        var all = await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10); // another instance's change shows within 10 min
            return await db.Parameters.AsNoTracking().ToDictionaryAsync(p => p.Key, p => p.Value, StringComparer.Ordinal, cancellationToken);
        });
        return all!.TryGetValue(key, out var value)
            ? int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture)
            : throw new InvalidOperationException($"The parameter {key} is missing: load docs/reference/seed/parameters.csv.");
    }

    public void Invalidate() => cache.Remove(CacheKey);

    /// <summary>V1 parameters are whole numbers of their unit (percent, hours, days, XAF...); a rate stays within 0..100.</summary>
    public static int Parse(string key, string value)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            throw DomainException.Invalid("value");
        var max = key == ParameterKeys.CommissionRate ? 100 : 1_000_000;
        var min = key is ParameterKeys.CommissionRate or ParameterKeys.Exemptions or ParameterKeys.CollectionRetries or ParameterKeys.DeliveryFeePerCity ? 0 : 1;
        if (number < min || number > max)
            throw DomainException.Invalid("value", FieldCodes.OutOfRange);
        return number;
    }
}
