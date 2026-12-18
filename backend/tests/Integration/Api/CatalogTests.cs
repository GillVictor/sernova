using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ServNova.Integration.Tests.Api;

/// <summary>S1-T6: EP-021, EP-022, EP-089 to EP-091, EP-115; services EP-016 (D55).</summary>
public sealed class CatalogTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private async Task<HttpClient> AdminAsync()
    {
        var admin = await _api.SignUpAsync();
        await _api.GrantAsync(admin, "categories.manage");
        return _api.Authorized(admin);
    }

    [Fact]
    public async Task S1_07_the_public_tree_has_the_four_families_in_order_with_their_children()
    {
        var tree = (await (await _api.CreateClient().GetAsync("/api/v1/categories")).ReadAsync<List<JsonElement>>())!;

        Assert.Equal(["Services numériques", "Services à domicile", "Travaux", "Vente de biens"], tree.Select(c => c.GetProperty("name").GetString()));
        var home = tree[1];
        Assert.Equal("Domicile", home.GetProperty("family").GetString());
        var sewing = home.GetProperty("children").EnumerateArray().First();
        Assert.Equal("Couture et retouches", sewing.GetProperty("name").GetString());
        Assert.Equal("Domicile", sewing.GetProperty("family").GetString());
        Assert.Equal("Retouches de vêtements", sewing.GetProperty("children")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_child_inherits_the_family_names_are_unique_under_a_parent_and_family_is_refused_on_a_child()
    {
        var client = await AdminAsync();
        var works = await _api.CategoryAsync("Travaux");

        var created = await client.PostAsJsonAsync("/api/v1/admin/categories", new { parentId = works, name = "Carrelage", order = 9 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.ReadAsync<JsonElement>();
        Assert.Equal("Travaux", body.GetProperty("family").GetString());
        Assert.Equal("N0", body.GetProperty("minVerificationLevel").GetString());

        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/admin/categories", new { parentId = works, name = "CARRELAGE", order = 1 }), HttpStatusCode.Conflict, "DUPLICATE_NAME");
        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync("/api/v1/admin/categories", new { parentId = works, name = "Toiture", order = 1, family = "Vente" }), "family", "NOT_ALLOWED");
        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync("/api/v1/admin/categories", new { name = "Sans famille", order = 1 }), "family", "REQUIRED");
    }

    [Fact]
    public async Task A_deactivated_category_leaves_the_public_tree_stays_in_the_admin_tree_and_blocks_children()
    {
        var client = await AdminAsync();
        var paint = await _api.CategoryAsync("Travaux/Peinture");

        var patched = await client.PatchAsJsonAsync($"/api/v1/admin/categories/{paint}", new { active = false });
        Assert.False((await patched.ReadAsync<JsonElement>()).GetProperty("active").GetBoolean());

        var publicTree = await (await _api.CreateClient().GetAsync("/api/v1/categories")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Peinture", publicTree);
        var adminTree = await (await client.GetAsync("/api/v1/admin/categories")).Content.ReadAsStringAsync();
        Assert.Contains("Peinture", adminTree);

        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/admin/categories", new { parentId = paint, name = "Peinture murale", order = 1 }), HttpStatusCode.UnprocessableEntity, "CATEGORY_INACTIVE");
        await ProblemAssert.IsAsync(await _api.CreateClient().GetAsync($"/api/v1/categories/{paint}/attributes"), HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/categories/{paint}/attributes")).StatusCode);
    }

    [Fact]
    public async Task Attributes_follow_the_options_rules()
    {
        var client = await AdminAsync();
        var garage = await _api.CategoryAsync("Vente de biens/Vide-grenier");

        var created = await client.PostAsJsonAsync($"/api/v1/admin/categories/{garage}/attributes", new { name = "État", valueType = "Liste", required = false, options = " Neuf , Bon état,Usé " });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("Neuf,Bon état,Usé", (await created.ReadAsync<JsonElement>()).GetProperty("options").GetString());

        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync($"/api/v1/admin/categories/{garage}/attributes", new { name = "Taille", valueType = "Liste", required = false }), "options", "REQUIRED");
        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync($"/api/v1/admin/categories/{garage}/attributes", new { name = "Couleur", valueType = "Liste", required = false, options = "Rouge,rouge" }), "options", "DUPLICATE");
        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync($"/api/v1/admin/categories/{garage}/attributes", new { name = "Poids", valueType = "Nombre", required = false, options = "1,2" }), "options", "NOT_ALLOWED");

        var list = await (await _api.CreateClient().GetAsync($"/api/v1/categories/{garage}/attributes")).ReadAsync<List<JsonElement>>();
        Assert.Single(list!);
    }

    [Fact]
    public async Task Category_routes_refuse_a_caller_without_the_permission()
    {
        var client = _api.Authorized(await _api.SignUpAsync());

        await ProblemAssert.IsAsync(await client.GetAsync("/api/v1/admin/categories"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/admin/categories", new { name = "X", order = 1, family = "Vente" }), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task A_provider_declares_one_to_three_active_leaf_services()
    {
        var provider = await _api.ProviderAsync();
        var client = _api.Authorized(provider);
        var alterations = await _api.CategoryAsync("Services à domicile/Couture et retouches/Retouches de vêtements");
        var garage = await _api.CategoryAsync("Vente de biens/Vide-grenier");

        var response = await client.PutAsJsonAsync("/api/v1/providers/me/services", new { serviceIds = new[] { garage, alterations } });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var services = await response.ReadAsync<List<JsonElement>>();
        Assert.Contains(services!, s => s.GetProperty("path").GetString() == "Services à domicile › Couture et retouches › Retouches de vêtements");

        var four = new[] { garage, alterations, await _api.CategoryAsync("Travaux/Plomberie"), await _api.CategoryAsync("Travaux/Peinture") };
        await ProblemAssert.IsAsync(await client.PutAsJsonAsync("/api/v1/providers/me/services", new { serviceIds = four }), HttpStatusCode.UnprocessableEntity, "SERVICE_LIMIT_EXCEEDED");
        await ProblemAssert.IsAsync(await client.PutAsJsonAsync("/api/v1/providers/me/services", new { serviceIds = new[] { await _api.CategoryAsync("Travaux") } }), HttpStatusCode.UnprocessableEntity, "CATEGORY_NOT_LEAF");
        await ProblemAssert.HasFieldErrorAsync(await client.PutAsJsonAsync("/api/v1/providers/me/services", new { serviceIds = Array.Empty<Guid>() }), "serviceIds", "REQUIRED");
    }

    [Fact]
    public async Task A_client_without_provider_profile_cannot_declare_services()
    {
        var client = _api.Authorized(await _api.SignUpAsync());

        var response = await client.PutAsJsonAsync("/api/v1/providers/me/services", new { serviceIds = new[] { await _api.CategoryAsync("Travaux/Plomberie") } });

        await ProblemAssert.IsAsync(response, HttpStatusCode.NotFound, "PROFILE_NOT_FOUND");
    }
}
