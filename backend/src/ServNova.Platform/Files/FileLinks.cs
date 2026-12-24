using System.Buffers.Binary;
using System.Security.Cryptography;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ServNova.Platform.Files;

/// <summary>
/// Short signed links (OP-13): token = file id, expiry and HMAC-SHA256 of both, in base64url. Nothing is
/// stored; a link cannot be changed to another file or a later expiry without the key.
/// </summary>
public sealed class FileLinks
{
    private const int MacSize = 32;
    private readonly byte[] _key;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _lifetime;

    public FileLinks(IOptions<FileSettings> options, IHostEnvironment environment, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        _key = SecretKey(options.Value.LinkKey, environment);
        _clock = clock;
        _lifetime = TimeSpan.FromMinutes(options.Value.LinkMinutes);
    }

    public (string Token, DateTimeOffset ExpiresAt) Create(Guid fileId)
    {
        var expiresAt = _clock.GetUtcNow() + _lifetime;
        var payload = new byte[24];
        fileId.TryWriteBytes(payload.AsSpan(0, 16));
        BinaryPrimitives.WriteInt64BigEndian(payload.AsSpan(16), expiresAt.ToUnixTimeSeconds());
        var token = new byte[24 + MacSize];
        payload.CopyTo(token, 0);
        HMACSHA256.HashData(_key, payload).CopyTo(token, 24);
        return (Convert.ToBase64String(token).TrimEnd('=').Replace('+', '-').Replace('/', '_'), DateTimeOffset.FromUnixTimeSeconds(expiresAt.ToUnixTimeSeconds()));
    }

    /// <summary>The file id of a valid, unexpired link; null otherwise.</summary>
    public Guid? Read(string token)
    {
        byte[] bytes;
        try
        {
            var base64 = (token ?? string.Empty).Replace('-', '+').Replace('_', '/');
            bytes = Convert.FromBase64String(base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '='));
        }
        catch (FormatException)
        {
            return null;
        }

        if (bytes.Length != 24 + MacSize)
            return null;
        var expected = HMACSHA256.HashData(_key, bytes.AsSpan(0, 24));
        if (!CryptographicOperations.FixedTimeEquals(expected, bytes.AsSpan(24)))
            return null;
        var expiry = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(16, 8)));
        return _clock.GetUtcNow() < expiry ? new Guid(bytes.AsSpan(0, 16)) : null;
    }

    private static byte[] SecretKey(string? base64, IHostEnvironment environment)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            if (environment.IsProduction())
                throw new InvalidOperationException(
                    "The secret Files__LinkKey is required in Production. On a development machine, start the API with the 'dev' launch profile " +
                    "(dotnet run --project src/ServNova.Api --launch-profile dev), see docs/depannage.md, P-04.");
            return RandomNumberGenerator.GetBytes(32);
        }

        var key = Convert.FromBase64String(base64);
        return key.Length >= 32 ? key : throw new InvalidOperationException("The secret Files__LinkKey must hold at least 32 bytes.");
    }
}
