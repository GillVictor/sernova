using System.Collections.Concurrent;
using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>
/// Counters per phone number (OP-38), in memory: V1 runs a single API instance (backend README).
/// A sliding window: an event older than the window no longer counts.
/// </summary>
public sealed class PhoneRateLimiter(TimeProvider clock)
{
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _events = new(StringComparer.Ordinal);

    /// <summary>Throws <see cref="RateLimitedException"/> when <paramref name="limit"/> events already happened in the window.</summary>
    public void EnsureAllowed(string bucket, string phone, int limit, TimeSpan window)
    {
        var queue = _events.GetOrAdd(bucket + ":" + phone, _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            var now = clock.GetUtcNow();
            while (queue.Count > 0 && queue.Peek() <= now - window)
                queue.Dequeue();
            if (queue.Count >= limit)
                throw new RateLimitedException(queue.Peek() + window - now);
        }
    }

    public void Hit(string bucket, string phone)
    {
        var queue = _events.GetOrAdd(bucket + ":" + phone, _ => new Queue<DateTimeOffset>());
        lock (queue)
            queue.Enqueue(clock.GetUtcNow());
    }

    public void Reset(string bucket, string phone) => _events.TryRemove(bucket + ":" + phone, out _);
}
