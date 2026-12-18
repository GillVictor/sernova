using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ServNova.Modules.Accounts.Domain;
using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>Sends an SMS. The real provider comes with OP-14b.</summary>
public interface ISmsSender
{
    Task SendCodeAsync(string phone, string code, SmsPurpose purpose, CancellationToken cancellationToken);
}

/// <summary>Writes the code in the application log, outside Production only (D48). Refuses to start in Production.</summary>
public sealed partial class ConsoleSmsSender : ISmsSender
{
    private readonly ILogger<ConsoleSmsSender> _logger;

    public ConsoleSmsSender(ILogger<ConsoleSmsSender> logger, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (environment.IsProduction())
            throw new InvalidOperationException("The console SMS sender is never used in Production.");
        _logger = logger;
    }

    public Task SendCodeAsync(string phone, string code, SmsPurpose purpose, CancellationToken cancellationToken)
    {
        LogCode(_logger, PhoneMask.Of(phone), purpose, code);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "DEV SMS to {Phone} ({Purpose}): code {Code}")]
    private static partial void LogCode(ILogger logger, string phone, SmsPurpose purpose, string code);
}

/// <summary>Logs show the last four digits of a phone number only.</summary>
public static class PhoneMask
{
    public static string Of(string phone) =>
        phone is { Length: > 4 } ? new string('*', phone.Length - 4) + phone[^4..] : "****";
}

/// <summary>D48: six-digit codes, stored as HMAC-SHA256 with a pepper, one live code per number and purpose.</summary>
public sealed class SmsCodes(
    IAccountsDb db,
    TimeProvider clock,
    ISmsSender sender,
    PhoneRateLimiter limiter,
    SmsPepper pepper,
    IOptions<AuthSettings> options)
{
    private const string Bucket = "sms";
    private readonly int _perHour = options.Value.SmsPerPhonePerHour;

    /// <summary>Replaces any live code, saves the new one, then sends it.</summary>
    public async Task SendAsync(string phone, SmsPurpose purpose, CancellationToken cancellationToken)
    {
        limiter.EnsureAllowed(Bucket, phone, _perHour, TimeSpan.FromHours(1));
        var live = await db.SmsCodes
            .Where(c => c.Phone == phone && c.Purpose == purpose && c.UsedAt == null)
            .ToListAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var last = live.MaxBy(c => c.CreatedAt);
        if (last is not null && now - last.CreatedAt < SmsCode.MinInterval)
            throw new RateLimitedException(last.CreatedAt + SmsCode.MinInterval - now);
        foreach (var code in live)
            code.Discard(clock);

        var value = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
        db.SmsCodes.Add(new SmsCode(clock, phone, purpose, Hash(value)));
        await db.SaveChangesAsync(cancellationToken);
        limiter.Hit(Bucket, phone);
        await sender.SendCodeAsync(phone, value, purpose, cancellationToken);
    }

    /// <summary>Checks and consumes the live code. A wrong code counts an attempt, which is saved even on refusal.</summary>
    public async Task ConsumeAsync(string phone, SmsPurpose purpose, string code, CancellationToken cancellationToken)
    {
        var live = await db.SmsCodes
            .Where(c => c.Phone == phone && c.Purpose == purpose && c.UsedAt == null)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DomainException("CODE_EXPIRED");
        try
        {
            live.Check(clock, Hash(code));
        }
        catch (DomainException)
        {
            await db.SaveChangesAsync(cancellationToken); // keep the attempt count
            throw;
        }
    }

    private string Hash(string code) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(pepper.Value, Encoding.ASCII.GetBytes(code)));
}

/// <summary>The pepper of the SMS code hashes (D48), read once at startup.</summary>
public sealed class SmsPepper(IOptions<AuthSettings> options, IHostEnvironment environment)
{
    public byte[] Value { get; } = SecretBytes.Read(options.Value.SmsCodePepper, "Auth__SmsCodePepper", environment);
}
