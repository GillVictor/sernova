using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>Response <c>tokenPair</c> (contract, Schémas).</summary>
public sealed record TokenPair(string AccessToken, string RefreshToken, int ExpiresIn);

/// <summary>
/// D47: access token = JWT HS256, 15 minutes, claims sub, jti, iat, exp only; refresh token = 256 random
/// bits, opaque, stored as SHA-256, rotated at each use, in a family revoked as a whole on reuse.
/// </summary>
public sealed class TokenService(IAccountsDb db, TimeProvider clock, SigningKeys keys, IActionLog actionLog, IOptions<AuthSettings> options)
{
    private readonly AuthSettings _settings = options.Value;

    /// <summary>Adds a refresh token to the context (the caller saves) and returns the pair.</summary>
    public TokenPair Issue(User user, Guid? familyId = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        var refresh = NewRefreshToken(out var refreshHash);
        db.RefreshTokens.Add(new RefreshToken(
            clock, user.Id, refreshHash, familyId ?? Guid.CreateVersion7(clock.GetUtcNow()), clock.GetUtcNow().AddDays(_settings.RefreshTokenDays)));
        return new TokenPair(AccessToken(user.Id), refresh, _settings.AccessTokenMinutes * 60);
    }

    /// <summary>EP-005: rotates a refresh token. Any refusal is final for the client (401, OP-33b).</summary>
    public async Task<TokenPair> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var current = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == Sha256(refreshToken), cancellationToken)
            ?? throw new DomainException("TOKEN_REVOKED");
        if (current.RevokedAt is not null)
        {
            // A token already rotated comes back: someone else holds the family. Revoke all of it.
            await RevokeFamilyAsync(current.FamilyId, cancellationToken);
            actionLog.Record(new ActionRecord(current.UserId, "accounts.refresh_reuse", "user", current.UserId.ToString()));
            await db.SaveChangesAsync(cancellationToken);
            throw new DomainException("TOKEN_REVOKED");
        }

        if (current.IsExpired(clock))
            throw new DomainException("TOKEN_EXPIRED");
        var user = await db.Users.SingleAsync(u => u.Id == current.UserId, cancellationToken);
        if (user.Status == AccountStatus.Suspendu)
            throw new DomainException("ACCOUNT_SUSPENDED");

        var pair = Issue(user, current.FamilyId);
        var next = db.RefreshTokens.Local.Single(t => t.TokenHash == Sha256(pair.RefreshToken));
        current.ReplaceBy(clock, next.Id);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Two rotations of the same token at the same time (revoked_at is a concurrency token): the second loses.
            throw new DomainException("TOKEN_REVOKED");
        }

        return pair;
    }

    public async Task RevokeFamilyOfAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var current = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == Sha256(refreshToken), cancellationToken);
        if (current is not null)
            await RevokeFamilyAsync(current.FamilyId, cancellationToken);
    }

    public async Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken)
    {
        var tokens = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var token in tokens)
            token.Revoke(clock);
    }

    private async Task RevokeFamilyAsync(Guid familyId, CancellationToken cancellationToken)
    {
        var tokens = await db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var token in tokens)
            token.Revoke(clock);
    }

    private string AccessToken(Guid userId)
    {
        var now = clock.GetUtcNow();
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7(now).ToString()),
            ]),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = now.AddMinutes(_settings.AccessTokenMinutes).UtcDateTime,
            Issuer = _settings.Issuer,
            Audience = _settings.Audience,
            SigningCredentials = new SigningCredentials(keys.Current, SecurityAlgorithms.HmacSha256),
        };
        return new JwtSecurityTokenHandler().CreateEncodedJwt(descriptor);
    }

    private static string NewRefreshToken(out string hash)
    {
        var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        hash = Sha256(token);
        return token;
    }

    public static string Sha256(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}

/// <summary>The signing key of the access tokens, read once (D47: at least 256 bits, with a key id).</summary>
public sealed class SigningKeys
{
    public SigningKeys(IOptions<AuthSettings> options, Microsoft.Extensions.Hosting.IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        var bytes = SecretBytes.Read(options.Value.SigningKey, "Auth__SigningKey", environment);
        Current = new SymmetricSecurityKey(bytes) { KeyId = options.Value.KeyId };
    }

    public SymmetricSecurityKey Current { get; }
}

/// <summary>Reads a base64 secret of 32 bytes or more. Outside Production a missing secret is replaced by a random one.</summary>
public static class SecretBytes
{
    public static byte[] Read(string? base64, string name, Microsoft.Extensions.Hosting.IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (string.IsNullOrWhiteSpace(base64))
        {
            if (environment.EnvironmentName == "Production")
                throw new InvalidOperationException(
                    $"The secret {name} is required in Production. On a development machine, start the API with the 'dev' launch profile " +
                    "(dotnet run --project src/ServNova.Api --launch-profile dev), see docs/depannage.md, P-04.");
            return RandomNumberGenerator.GetBytes(32); // development and tests: valid until the next restart
        }

        var bytes = Convert.FromBase64String(base64);
        if (bytes.Length < 32)
            throw new InvalidOperationException($"The secret {name} must hold at least 32 bytes (256 bits).");
        return bytes;
    }
}
