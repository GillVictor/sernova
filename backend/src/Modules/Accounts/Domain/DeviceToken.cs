using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>JetonAppareil (dictionary): push notification token of a device (D50).</summary>
public sealed class DeviceToken : Entity
{
    public const int MaxDevicesPerUser = 10;
    public const int MaxTokenLength = 1024;

    private DeviceToken()
    {
    }

    public DeviceToken(TimeProvider clock, Guid userId, string fcmToken, DevicePlatform platform)
        : base(clock)
    {
        UserId = userId;
        FcmToken = fcmToken;
        Platform = platform;
        LastUsedAt = CreatedAt;
    }

    public Guid UserId { get; private set; }

    public string FcmToken { get; private set; } = null!;

    public DevicePlatform Platform { get; private set; }

    public DateTimeOffset LastUsedAt { get; private set; }

    /// <summary>The device changed hands, or was seen again.</summary>
    public void BelongTo(TimeProvider clock, Guid userId, DevicePlatform platform)
    {
        UserId = userId;
        Platform = platform;
        LastUsedAt = clock.GetUtcNow();
        Touch(clock);
    }
}
