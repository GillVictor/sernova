using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServNova.Persistence.Seed;

namespace ServNova.Integration.Tests.Api;

/// <summary>S1-T2 (localities), S1-T5 (permissions), S1-T9 (parameters), admin users (EP-079).</summary>
public sealed class AdminTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task Without_q_the_search_lists_the_cities_by_name()
    {
        var cities = await (await _api.CreateClient().GetAsync("/api/v1/locations?countryCode=CG")).ReadAsync<List<JsonElement>>();

        Assert.Equal(17, cities!.Count);
        var names = cities.Select(c => c.GetProperty("city").GetString()!).ToList();
        Assert.Equal(names.OrderBy(ServNova.Modules.Accounts.Domain.CityKey.Of, StringComparer.Ordinal), names);
        Assert.All(cities, c => Assert.False(c.TryGetProperty("latitude", out _)));
    }

    [Fact]
    public async Task The_search_ignores_accents_dashes_and_case_and_puts_prefixes_first()
    {
        var client = _api.CreateClient();

        var found = await (await client.GetAsync("/api/v1/locations?q=pointe%20noire")).ReadAsync<List<JsonElement>>();
        Assert.Equal("Pointe-Noire", found![0].GetProperty("city").GetString());

        Assert.Empty((await (await client.GetAsync("/api/v1/locations?countryCode=SN")).ReadAsync<List<JsonElement>>())!);
        await ProblemAssert.HasFieldErrorAsync(await client.GetAsync("/api/v1/locations?limit=101"), "limit", "OUT_OF_RANGE");
        Assert.Equal(2, (await (await client.GetAsync("/api/v1/locations?limit=2")).ReadAsync<List<JsonElement>>())!.Count);
    }

    [Fact]
    public async Task S1_08_an_admin_route_refuses_a_caller_without_the_permission()
    {
        var session = await _api.SignUpAsync();
        var body = new { countryCode = "CG", city = "Ouesso", district = "Centre", latitude = 1.61m, longitude = 16.05m };

        await ProblemAssert.IsAsync(await _api.CreateClient().PostAsJsonAsync("/api/v1/admin/locations", body), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        await ProblemAssert.IsAsync(await _api.Authorized(session).PostAsJsonAsync("/api/v1/admin/locations", body), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.IsAsync(await _api.Authorized(session).GetAsync("/api/v1/admin/parameters"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.IsAsync(await _api.Authorized(session).GetAsync("/api/v1/admin/users"), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task A_district_is_added_once_whatever_its_spelling()
    {
        var admin = await _api.SignUpAsync();
        await _api.GrantAsync(admin, "locations.manage");
        var client = _api.Authorized(admin);

        var created = await client.PostAsJsonAsync("/api/v1/admin/locations", new { countryCode = "CG", city = "Brazzaville", district = "Mikalou", latitude = -4.26m, longitude = 15.28m });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("Mikalou", (await created.ReadAsync<JsonElement>()).GetProperty("district").GetString());

        var duplicate = await client.PostAsJsonAsync("/api/v1/admin/locations", new { countryCode = "cg", city = "brazzaville", district = "mikàlou", latitude = -4.26m, longitude = 15.28m });
        await ProblemAssert.IsAsync(duplicate, HttpStatusCode.Conflict, "DUPLICATE_LOCATION");

        await ProblemAssert.HasFieldErrorAsync(
            await client.PostAsJsonAsync("/api/v1/admin/locations", new { countryCode = "CG", city = "Nulle part", latitude = 91m, longitude = 0m }), "latitude", "OUT_OF_RANGE");

        var found = await (await _api.CreateClient().GetAsync("/api/v1/locations?q=mikal")).ReadAsync<List<JsonElement>>();
        Assert.Contains(found!, l => l.GetProperty("district").GetString() == "Mikalou");
    }

    [Fact]
    public async Task Permissions_are_replaced_logged_and_visible_in_the_account()
    {
        var manager = await _api.SignUpAsync();
        await _api.GrantAsync(manager, "permissions.manage");
        var target = await _api.SignUpAsync();
        var client = _api.Authorized(manager);

        var response = await client.PutAsJsonAsync($"/api/v1/admin/users/{target.UserId}/permissions", new { codes = new[] { "journal.read", "categories.manage" } });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["categories.manage", "journal.read"], (await response.ReadAsync<JsonElement>()).GetProperty("codes").EnumerateArray().Select(c => c.GetString()));

        var account = await (await _api.Authorized(target).GetAsync("/api/v1/users/me")).ReadAsync<JsonElement>();
        Assert.Equal(["categories.manage", "journal.read"], account.GetProperty("permissions").EnumerateArray().Select(c => c.GetString()));

        await client.PutAsJsonAsync($"/api/v1/admin/users/{target.UserId}/permissions", new { codes = new[] { "journal.read", "categories.manage" } });
        await using var db = _api.NewContext();
        var logs = await db.Set<ServNova.Modules.Notifications.Domain.ActionLogEntry>()
            .Where(a => a.Action == "permissions.update" && a.ObjectId == target.UserId.ToString()).ToListAsync();
        Assert.Single(logs); // a change that changes nothing writes nothing
        Assert.Contains("journal.read", logs[0].Details);
    }

    [Fact]
    public async Task Unknown_or_duplicate_codes_and_unknown_users_are_refused()
    {
        var manager = await _api.SignUpAsync();
        await _api.GrantAsync(manager, "permissions.manage");
        var client = _api.Authorized(manager);

        await ProblemAssert.IsAsync(await client.PutAsJsonAsync($"/api/v1/admin/users/{manager.UserId}/permissions", new { codes = new[] { "permissions.manage", "tout.faire" } }), HttpStatusCode.UnprocessableEntity, "UNKNOWN_PERMISSION");
        await ProblemAssert.HasFieldErrorAsync(await client.PutAsJsonAsync($"/api/v1/admin/users/{manager.UserId}/permissions", new { codes = new[] { "journal.read", "journal.read" } }), "codes", "DUPLICATE");
        await ProblemAssert.IsAsync(await client.PutAsJsonAsync($"/api/v1/admin/users/{Guid.CreateVersion7()}/permissions", new { codes = Array.Empty<string>() }), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task The_last_permission_manager_keeps_the_permission()
    {
        await using (var db = _api.NewContext())
            db.UserPermissions.RemoveRange(db.UserPermissions); // this database starts without any manager
        var manager = await _api.SignUpAsync();
        await _api.GrantAsync(manager, "permissions.manage");

        var response = await _api.Authorized(manager).PutAsJsonAsync($"/api/v1/admin/users/{manager.UserId}/permissions", new { codes = Array.Empty<string>() });

        await ProblemAssert.IsAsync(response, HttpStatusCode.Conflict, "LAST_PERMISSION_MANAGER");
    }

    [Fact]
    public async Task S1_10_a_parameter_change_is_validated_logged_and_read_back()
    {
        var admin = await _api.SignUpAsync();
        await _api.GrantAsync(admin, "settings.manage");
        var client = _api.Authorized(admin);

        var list = await (await client.GetAsync("/api/v1/admin/parameters")).ReadAsync<List<JsonElement>>();
        Assert.Contains(list!, p => p.GetProperty("key").GetString() == "tauxCommission" && p.GetProperty("value").GetString() == "5");

        var changed = await client.PatchAsJsonAsync("/api/v1/admin/parameters/delaiReponsePrestataire", new { value = "24" });
        Assert.Equal("24", (await changed.ReadAsync<JsonElement>()).GetProperty("value").GetString());
        await using (var scope = _api.Services.CreateAsyncScope())
            Assert.Equal(24, await scope.ServiceProvider.GetRequiredService<ServNova.Platform.IPlatformParameters>().GetIntAsync("delaiReponsePrestataire"));

        await ProblemAssert.HasFieldErrorAsync(await client.PatchAsJsonAsync("/api/v1/admin/parameters/tauxCommission", new { value = "101" }), "value", "OUT_OF_RANGE");
        await ProblemAssert.HasFieldErrorAsync(await client.PatchAsJsonAsync("/api/v1/admin/parameters/tauxCommission", new { value = "4.5" }), "value", "INVALID");
        await ProblemAssert.IsAsync(await client.PatchAsJsonAsync("/api/v1/admin/parameters/inconnu", new { value = "1" }), HttpStatusCode.NotFound, "NOT_FOUND");

        await using var db = _api.NewContext();
        Assert.True(await db.Set<ServNova.Modules.Notifications.Domain.ActionLogEntry>().AnyAsync(a => a.Action == "parameters.update" && a.ObjectId == "delaiReponsePrestataire"));
    }

    [Fact]
    public async Task The_admin_user_list_pages_and_filters()
    {
        var admin = await _api.SignUpAsync(displayName: "Admin Liste");
        await _api.GrantAsync(admin, "users.manage");
        await _api.SignUpAsync(displayName: "Zoé Recherche");
        var client = _api.Authorized(admin);

        var page = await (await client.GetAsync("/api/v1/admin/users?limit=1")).ReadAsync<JsonElement>();
        Assert.Single(page.GetProperty("items").EnumerateArray());
        var next = page.GetProperty("nextCursor").GetString();
        Assert.NotNull(next);
        var second = await (await client.GetAsync($"/api/v1/admin/users?limit=1&cursor={next}")).ReadAsync<JsonElement>();
        Assert.NotEqual(page.GetProperty("items")[0].GetProperty("user").GetProperty("id").GetString(), second.GetProperty("items")[0].GetProperty("user").GetProperty("id").GetString());

        var search = await (await client.GetAsync("/api/v1/admin/users?q=zoé")).ReadAsync<JsonElement>();
        Assert.Equal("Zoé Recherche", search.GetProperty("items").EnumerateArray().Single().GetProperty("user").GetProperty("displayName").GetString());
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync($"/api/v1/admin/users/{admin.UserId}/suspend", new { reason = "test" }), HttpStatusCode.Forbidden, "CANNOT_SUSPEND_SELF");
    }

    [Fact]
    public async Task The_reference_data_loader_can_be_replayed_without_duplicates()
    {
        await using (var scope = _api.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ReferenceDataSeeder>().SeedAsync(allowUnverifiedCoordinates: true);

        await using var db = _api.NewContext();
        Assert.Equal(2, await db.Countries.CountAsync());
        Assert.Equal(37, await db.Locations.CountAsync(l => l.District == null));
        Assert.Equal(277, await db.Locations.CountAsync(l => l.District != null));
        Assert.Equal(11, await db.Permissions.CountAsync());
        Assert.Equal(17, await db.Parameters.CountAsync());
    }

    /// <summary>D92: every locality now has a verified source, so production loads the same files.</summary>
    [Fact]
    public async Task Outside_development_the_verified_localities_are_loaded()
    {
        await using var scope = _api.Services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ReferenceDataSeeder>().SeedAsync(allowUnverifiedCoordinates: false);
    }

    [Fact]
    public void Outside_development_unverified_coordinates_are_refused()
    {
        Assert.Throws<InvalidOperationException>(() => ReferenceDataSeeder.EnsureVerified("Kinkala", "a verifier", allowUnverified: false));
        ReferenceDataSeeder.EnsureVerified("Kinkala", "a verifier", allowUnverified: true);
        ReferenceDataSeeder.EnsureVerified("Kinkala", "verifie", allowUnverified: false);
    }
}
