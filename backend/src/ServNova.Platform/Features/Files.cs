using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ServNova.Platform.Files;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Platform.Features;

public sealed record FileCreated(Guid FileId);

/// <summary>
/// EP-024: POST /files (multipart: purpose, file). Private by default. The real type is read from the
/// content (415 FILE_TYPE_NOT_ALLOWED), the size is capped (413 FILE_TOO_LARGE).
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/files")]
[EnableRateLimiting(Policies.StrictRateLimit)]
public sealed class UploadFileEndpoint(IPlatformDb db, TimeProvider clock, ICurrentUser current, IFileStorage storage, IOptions<FileSettings> options) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(20 * 1024 * 1024)] // hard stop; the business limit below answers 413 in problem+json
    public async Task<IActionResult> Post([FromForm] FilePurpose? purpose, IFormFile? file, CancellationToken cancellationToken)
    {
        if (purpose is null || !Enum.IsDefined(purpose.Value))
            throw DomainException.Invalid("purpose", purpose is null ? FieldCodes.Required : FieldCodes.Invalid);
        if (file is null || file.Length == 0)
            throw DomainException.Invalid("file", FieldCodes.Required);
        if (file.Length > options.Value.MaxBytes)
            throw new DomainException("FILE_TOO_LARGE");

        await using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();
        var mime = FileTypes.Detect(bytes) ?? throw new DomainException("FILE_TYPE_NOT_ALLOWED");
        if (purpose is FilePurpose.PhotoArticle or FilePurpose.PhotoProfil && !mime.StartsWith("image/", StringComparison.Ordinal))
            throw new DomainException("FILE_TYPE_NOT_ALLOWED"); // a photo shown to everyone is an image, never a PDF (D75)

        var key = $"{clock.GetUtcNow():yyyy/MM}/{Guid.CreateVersion7(clock.GetUtcNow()):N}";
        buffer.Position = 0;
        await storage.SaveAsync(key, buffer, cancellationToken);
        var name = Path.GetFileName(file.FileName ?? "fichier");
        var stored = new StoredFile(clock, current.Id, purpose.Value, key, name.Length > 200 ? name[..200] : name, mime, bytes.Length,
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        db.Files.Add(stored);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new FileCreated(stored.Id));
    }
}

public sealed record FileLink(string Url, DateTimeOffset ExpiresAt);

/// <summary>EP-025: GET /files/{id}/url. The owner, or a reader allowed by a module rule; otherwise 403 FILE_NOT_OWNED.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/files")]
public sealed class FileUrlEndpoint(IPlatformDb db, ICurrentUser current, FileLinks links, IEnumerable<IFileAccessRule> rules) : ControllerBase
{
    [HttpGet("{id:guid}/url")]
    public async Task<FileLink> Get(Guid id, CancellationToken cancellationToken)
    {
        var file = await db.Files.AsNoTracking().SingleOrDefaultAsync(f => f.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (file.OwnerId != current.Id)
        {
            var permissions = await current.GetPermissionsAsync(cancellationToken);
            var allowed = false;
            foreach (var rule in rules)
                allowed = allowed || await rule.AllowsAsync(file, current.Id, permissions, cancellationToken);
            if (!allowed)
                throw new DomainException("FILE_NOT_OWNED");
        }

        var (token, expiresAt) = links.Create(file.Id);
        return new FileLink($"/{Policies.ApiBase}/files/content/{token}", expiresAt);
    }
}

/// <summary>EP-114: GET /files/content/{token}. Public, by signed link only; never cached; the token is masked in the logs.</summary>
[ApiController]
[Route(Policies.ApiBase + "/files/content")]
public sealed class FileContentEndpoint(IPlatformDb db, FileLinks links, IFileStorage storage) : ControllerBase
{
    [HttpGet("{token}")]
    public async Task<IActionResult> Get(string token, CancellationToken cancellationToken)
    {
        var id = links.Read(token) ?? throw new DomainException("UNAUTHENTICATED");
        var file = await db.Files.AsNoTracking().SingleOrDefaultAsync(f => f.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        var content = await storage.OpenAsync(file.StorageKey, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(content, file.MimeType, file.OriginalName);
    }
}
