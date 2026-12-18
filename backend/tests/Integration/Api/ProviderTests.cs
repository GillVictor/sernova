using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ServNova.Integration.Tests.Api;

/// <summary>S1-T8: EP-011, EP-014 to EP-020, EP-124 (scenarios S1-04 to S1-06).</summary>
public sealed class ProviderTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task S1_04_activation_creates_an_active_profile_with_its_services_and_the_capacity()
    {
        var session = await _api.SignUpAsync();
        var client = _api.Authorized(session);
        var services = new[] { await _api.CategoryAsync("Vente de biens/Vide-grenier"), await _api.CategoryAsync("Services à domicile/Couture et retouches/Retouches de vêtements") };

        var response = await client.PostAsJsonAsync("/api/v1/users/me/provider", new
        {
            businessName = "Atelier Mapassa", workLocationId = await _api.CityAsync("Brazzaville"), coverageMode = "Ville", serviceIds = services,
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var profile = await response.ReadAsync<JsonElement>();
        Assert.Equal("Actif", profile.GetProperty("status").GetString());
        Assert.Equal("N1", profile.GetProperty("level").GetString());
        Assert.Equal(2, profile.GetProperty("services").GetArrayLength());
        Assert.Equal("Brazzaville", profile.GetProperty("workLocation").GetProperty("city").GetString());

        var account = await (await client.GetAsync("/api/v1/users/me")).ReadAsync<JsonElement>();
        Assert.Equal(["Client", "Prestataire"], account.GetProperty("capacities").EnumerateArray().Select(c => c.GetString()));
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/users/me/provider", new
        {
            businessName = "Encore", workLocationId = await _api.CityAsync("Brazzaville"), coverageMode = "Ville", serviceIds = services,
        }), HttpStatusCode.Conflict, "PROVIDER_ALREADY_ACTIVE");
    }

    [Fact]
    public async Task Activation_is_all_or_nothing_when_a_service_is_refused()
    {
        var session = await _api.SignUpAsync();
        var client = _api.Authorized(session);

        var response = await client.PostAsJsonAsync("/api/v1/users/me/provider", new
        {
            businessName = "Trop de services", workLocationId = await _api.CityAsync("Dolisie"), coverageMode = "Rayon", radiusKm = 20,
            serviceIds = new[] { await _api.CategoryAsync("Travaux") },
        });

        await ProblemAssert.IsAsync(response, HttpStatusCode.UnprocessableEntity, "CATEGORY_NOT_LEAF");
        await ProblemAssert.IsAsync(await client.GetAsync("/api/v1/providers/me"), HttpStatusCode.NotFound, "PROFILE_NOT_FOUND");
    }

    [Fact]
    public async Task The_radius_is_required_in_radius_mode_only()
    {
        var client = _api.Authorized(await _api.SignUpAsync());

        var response = await client.PostAsJsonAsync("/api/v1/users/me/provider", new
        {
            businessName = "Sans rayon", workLocationId = await _api.CityAsync("Dolisie"), coverageMode = "Rayon",
            serviceIds = new[] { await _api.CategoryAsync("Travaux/Plomberie") },
        });

        await ProblemAssert.IsAsync(response, HttpStatusCode.UnprocessableEntity, "RADIUS_REQUIRED");
    }

    [Fact]
    public async Task S1_05_the_active_location_must_point_to_a_filled_address()
    {
        var provider = await _api.ProviderAsync();
        var client = _api.Authorized(provider);

        await ProblemAssert.IsAsync(await client.PatchAsJsonAsync("/api/v1/providers/me", new { activeLocation = "Domicile" }), HttpStatusCode.UnprocessableEntity, "ACTIVE_LOCATION_EMPTY");

        var patched = await client.PatchAsJsonAsync("/api/v1/providers/me", new { homeLocationId = await _api.CityAsync("Pointe-Noire"), activeLocation = "Domicile", description = "Retouches rapides", portfolioUrl = "https://exemple.cg/atelier" });
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        var profile = await patched.ReadAsync<JsonElement>();
        Assert.Equal("Domicile", profile.GetProperty("activeLocation").GetString());
        Assert.True(profile.GetProperty("profileCompleteness").GetInt32() > 50);

        var cleared = await client.PatchAsync("/api/v1/providers/me", JsonContent.Create(new Dictionary<string, object?> { ["description"] = null }));
        Assert.Equal(JsonValueKind.Null, (await cleared.ReadAsync<JsonElement>()).GetProperty("description").ValueKind);
        await ProblemAssert.HasFieldErrorAsync(await client.PatchAsJsonAsync("/api/v1/providers/me", new { portfolioUrl = "http://pas-https.cg" }), "portfolioUrl", "INVALID");
    }

    [Fact]
    public async Task S1_06_the_public_profile_shows_no_home_no_contact_and_hides_an_inactive_profile()
    {
        var provider = await _api.ProviderAsync();
        await _api.Authorized(provider).PatchAsJsonAsync("/api/v1/providers/me", new { homeLocationId = await _api.CityAsync("Pointe-Noire"), activeLocation = "Domicile" });

        var response = await _api.CreateClient().GetAsync($"/api/v1/providers/{provider.UserId}");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(provider.Phone, text);
        Assert.DoesNotContain("homeLocation", text);
        var profile = JsonDocument.Parse(text).RootElement;
        Assert.Equal("Pointe-Noire", profile.GetProperty("city").GetString());
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("quartier").ValueKind);
        Assert.Equal(1, profile.GetProperty("services").GetArrayLength());

        await ProblemAssert.IsAsync(await _api.CreateClient().GetAsync($"/api/v1/providers/{Guid.CreateVersion7()}"), HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.Empty((await (await _api.CreateClient().GetAsync($"/api/v1/providers/{provider.UserId}/reviews")).ReadAsync<JsonElement>()).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task A_verification_needs_an_own_file_and_one_pending_request_per_type()
    {
        var provider = await _api.ProviderAsync();
        var client = _api.Authorized(provider);
        var stranger = _api.Authorized(await _api.SignUpAsync());
        var ownFile = await UploadAsync(client);
        var otherFile = await UploadAsync(stranger);

        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/providers/me/verifications", new { type = "Identite", fileId = otherFile }), HttpStatusCode.Forbidden, "FILE_NOT_OWNED");
        var created = await client.PostAsJsonAsync("/api/v1/providers/me/verifications", new { type = "Identite", fileId = ownFile });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("EnAttente", (await created.ReadAsync<JsonElement>()).GetProperty("status").GetString());
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/providers/me/verifications", new { type = "Identite", fileId = ownFile }), HttpStatusCode.Conflict, "VERIFICATION_PENDING");
        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync("/api/v1/providers/me/verifications", new { type = "Telephone", fileId = ownFile }), "type", "NOT_ALLOWED");

        var list = await (await client.GetAsync("/api/v1/providers/me/verifications")).ReadAsync<List<JsonElement>>();
        Assert.Single(list!);
        await ProblemAssert.IsAsync(await stranger.GetAsync("/api/v1/providers/me/verifications"), HttpStatusCode.NotFound, "PROFILE_NOT_FOUND");
    }

    [Fact]
    public async Task The_courier_capacity_is_activated_once()
    {
        var session = await _api.SignUpAsync();
        var client = _api.Authorized(session);
        var body = new { locationId = await _api.CityAsync("Brazzaville"), coverageMode = "Ville" };

        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/users/me/courier", body)).StatusCode);
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/users/me/courier", body), HttpStatusCode.Conflict, "COURIER_ALREADY_ACTIVE");
        var account = await (await client.GetAsync("/api/v1/users/me")).ReadAsync<JsonElement>();
        Assert.Contains("Livreur", account.GetProperty("capacities").EnumerateArray().Select(c => c.GetString()));
    }

    private static async Task<Guid> UploadAsync(HttpClient client)
    {
        var file = new ByteArrayContent([0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34]); // %PDF-1.4
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var response = await client.PostAsync("/api/v1/files", new MultipartFormDataContent { { new StringContent("Verification"), "purpose" }, { file, "file", "piece.pdf" } });
        return (await response.ReadAsync<JsonElement>()).GetProperty("fileId").GetGuid();
    }
}
