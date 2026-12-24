using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ServNova.Integration.Tests.Api;

/// <summary>S1-T7: EP-024, EP-025, EP-114 (scenario S1-09).</summary>
public sealed class FilesTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 1, 2, 3, 4];
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private static MultipartFormDataContent Form(byte[] bytes, string name = "piece.png", string purpose = "Verification", string declaredType = "image/png")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(declaredType);
        return new MultipartFormDataContent { { new StringContent(purpose), "purpose" }, { file, "file", name } };
    }

    [Fact]
    public async Task The_owner_uploads_gets_a_short_link_and_reads_the_content_without_cache()
    {
        var owner = await _api.SignUpAsync();
        var client = _api.Authorized(owner);

        var upload = await client.PostAsync("/api/v1/files", Form(Png));
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var fileId = (await upload.ReadAsync<JsonElement>()).GetProperty("fileId").GetGuid();

        var link = await (await client.GetAsync($"/api/v1/files/{fileId}/url")).ReadAsync<JsonElement>();
        var url = link.GetProperty("url").GetString()!;
        Assert.StartsWith("/api/v1/files/content/", url, StringComparison.Ordinal);
        Assert.Equal(_api.Clock.GetUtcNow().AddMinutes(5).ToUnixTimeSeconds(), link.GetProperty("expiresAt").GetDateTimeOffset().ToUnixTimeSeconds());

        var content = await _api.CreateClient().GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, content.StatusCode);
        Assert.Equal("image/png", content.Content.Headers.ContentType?.MediaType);
        Assert.True(content.Headers.CacheControl?.NoStore);
        Assert.Equal(Png, await content.Content.ReadAsByteArrayAsync());

        _api.Clock.Advance(TimeSpan.FromMinutes(6));
        await ProblemAssert.IsAsync(await _api.CreateClient().GetAsync(url), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        await ProblemAssert.IsAsync(await _api.CreateClient().GetAsync(url[..^4] + "AAAA"), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task S1_09_a_forbidden_type_or_a_too_large_file_is_refused_whatever_the_declared_type()
    {
        var client = _api.Authorized(await _api.SignUpAsync());

        await ProblemAssert.IsAsync(await client.PostAsync("/api/v1/files", Form("MZ executable"u8.ToArray(), "photo.png")), HttpStatusCode.UnsupportedMediaType, "FILE_TYPE_NOT_ALLOWED");
        var big = new byte[100_001];
        Png.CopyTo(big, 0);
        await ProblemAssert.IsAsync(await client.PostAsync("/api/v1/files", Form(big)), HttpStatusCode.RequestEntityTooLarge, "FILE_TOO_LARGE");
        await ProblemAssert.HasFieldErrorAsync(await client.PostAsync("/api/v1/files", Form(Png, purpose: "Autre")), "purpose", "INVALID");
        // A photo shown to everyone is an image: a PDF is refused (D75).
        await ProblemAssert.IsAsync(await client.PostAsync("/api/v1/files", Form("%PDF-1.7 x"u8.ToArray(), "article.pdf", purpose: "PhotoArticle")),
            HttpStatusCode.UnsupportedMediaType, "FILE_TYPE_NOT_ALLOWED");
    }

    [Fact]
    public async Task Another_user_gets_no_link_to_a_private_file_but_a_verifier_does()
    {
        var owner = await _api.SignUpAsync();
        var upload = await _api.Authorized(owner).PostAsync("/api/v1/files", Form(Png));
        var fileId = (await upload.ReadAsync<JsonElement>()).GetProperty("fileId").GetGuid();

        await ProblemAssert.IsAsync(await _api.Authorized(await _api.SignUpAsync()).GetAsync($"/api/v1/files/{fileId}/url"), HttpStatusCode.Forbidden, "FILE_NOT_OWNED");

        var verifier = await _api.SignUpAsync();
        await _api.GrantAsync(verifier, "profiles.verify");
        Assert.Equal(HttpStatusCode.OK, (await _api.Authorized(verifier).GetAsync($"/api/v1/files/{fileId}/url")).StatusCode);
        await ProblemAssert.IsAsync(await _api.Authorized(owner).GetAsync($"/api/v1/files/{Guid.CreateVersion7()}/url"), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task Uploading_needs_a_session()
    {
        await ProblemAssert.IsAsync(await _api.CreateClient().PostAsync("/api/v1/files", Form(Png)), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }
}
