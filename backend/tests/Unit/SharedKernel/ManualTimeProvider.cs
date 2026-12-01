namespace ServNova.Unit.Tests.SharedKernel;

/// <summary>A clock the test moves by hand. The code under test never reads the real time.</summary>
public sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
