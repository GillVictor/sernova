using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Notifications.Domain;

namespace ServNova.Integration.Tests.Api;

/// <summary>Lot 2: offers and articles (EP-026 to EP-032, EP-035, EP-037), slots (EP-033, EP-034), review (EP-086 to EP-088).</summary>
public sealed class OfferTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Plumbing = "Travaux/Plomberie";
    private const string Flea = "Vente de biens/Vide-grenier";
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private async Task<JsonElement> CreateServiceAsync(HttpClient client, string title = "Réparation de fuite", long price = 15000, string modality = "ADomicile")
    {
        var response = await client.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Plumbing), title, description = "Intervention rapide, pièces en sus.",
            type = "Service", modality, pricingMode = "Fixe", price = new { amount = price, currency = "XAF" },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadAsync<JsonElement>())!;
    }

    private static async Task<JsonElement> PublishAsync(HttpClient client, JsonElement offer)
    {
        var response = await client.PostAsync($"/api/v1/offers/{offer.GetProperty("id").GetString()}/publish", null);
        response.EnsureSuccessStatusCode();
        return (await response.ReadAsync<JsonElement>())!;
    }

    [Fact]
    public async Task A_provider_creates_a_draft_publishes_it_and_the_offer_is_found_by_the_search()
    {
        var provider = await _api.ProviderAsync(Plumbing);
        var client = _api.Authorized(provider);

        var draft = await CreateServiceAsync(client);
        Assert.Equal("Brouillon", draft.GetProperty("status").GetString());
        Assert.Equal(15000, draft.GetProperty("price").GetProperty("amount").GetInt64());
        Assert.Equal("XAF", draft.GetProperty("currency").GetString());
        var id = draft.GetProperty("id").GetString();

        // A draft is invisible to others, visible to its owner.
        var anonymous = _api.CreateClient();
        await ProblemAssert.IsAsync(await anonymous.GetAsync($"/api/v1/offers/{id}"), HttpStatusCode.NotFound, "NOT_FOUND");
        var own = await (await client.GetAsync($"/api/v1/offers/{id}")).ReadAsync<JsonElement>();
        Assert.Equal("Brouillon", own.GetProperty("offer").GetProperty("status").GetString());

        Assert.Equal("Publiee", (await PublishAsync(client, draft)).GetProperty("status").GetString());

        var page = await (await anonymous.GetAsync($"/api/v1/offers?q=fuite&locationId={await _api.CityAsync("Brazzaville")}")).ReadAsync<JsonElement>();
        var hit = page.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("offer").GetProperty("id").GetString() == id);
        Assert.Equal("Atelier Test", hit.GetProperty("provider").GetProperty("businessName").GetString());
        Assert.Equal("Plomberie", hit.GetProperty("offer").GetProperty("categoryName").GetString());
        Assert.Equal(0, hit.GetProperty("distanceKm").GetDouble());
        Assert.False(hit.GetProperty("provider").TryGetProperty("phone", out _));

        var detail = await (await anonymous.GetAsync($"/api/v1/offers/{id}")).ReadAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("offer").GetProperty("status").ValueKind); // the status is the owner's
        var mine = await (await client.GetAsync("/api/v1/offers/mine")).ReadAsync<JsonElement>();
        Assert.Equal(id, mine.GetProperty("items")[0].GetProperty("id").GetString());

        // The public profile lists it.
        var profile = await (await anonymous.GetAsync($"/api/v1/providers/{provider.UserId}")).ReadAsync<JsonElement>();
        Assert.Equal(id, profile.GetProperty("offers")[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task The_search_applies_the_coverage_unless_the_offer_is_remote()
    {
        var provider = await _api.ProviderAsync(Plumbing); // covers Brazzaville (Ville)
        var client = _api.Authorized(provider);
        var home = (await CreateServiceAsync(client, "Débouchage Brazzaville")).GetProperty("id").GetString();
        await PublishAsync(client, (await (await client.GetAsync("/api/v1/offers/mine")).ReadAsync<JsonElement>()).GetProperty("items")[0]);
        var remote = await CreateServiceAsync(client, "Conseil plomberie en ligne", modality: "ADistance");
        await PublishAsync(client, remote);

        var anonymous = _api.CreateClient();
        var inPointeNoire = await (await anonymous.GetAsync($"/api/v1/offers?q=plomb&locationId={await _api.CityAsync("Pointe-Noire")}")).ReadAsync<JsonElement>();
        var ids = inPointeNoire.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("offer").GetProperty("id").GetString()).ToList();
        Assert.Contains(remote.GetProperty("id").GetString(), ids);
        Assert.DoesNotContain(home, ids);

        var everywhere = await (await anonymous.GetAsync($"/api/v1/offers?q=Débouchage&locationId={await _api.CityAsync("Pointe-Noire")}&coverageOnly=false")).ReadAsync<JsonElement>();
        Assert.True(everywhere.GetProperty("items")[0].GetProperty("distanceKm").GetDouble() > 300);
    }

    [Fact]
    public async Task The_search_pages_with_an_opaque_cursor_and_refuses_a_damaged_one()
    {
        var client = _api.Authorized(await _api.ProviderAsync(Plumbing));
        for (var i = 0; i < 3; i++)
            await PublishAsync(client, await CreateServiceAsync(client, $"Pagination {i}", 1000 + i));

        var anonymous = _api.CreateClient();
        var first = await (await anonymous.GetAsync("/api/v1/offers?q=Pagination&sort=price&limit=2")).ReadAsync<JsonElement>();
        Assert.Equal(2, first.GetProperty("items").GetArrayLength());
        Assert.Equal(1000, first.GetProperty("items")[0].GetProperty("offer").GetProperty("price").GetProperty("amount").GetInt64());
        var cursor = first.GetProperty("nextCursor").GetString();
        var second = await (await anonymous.GetAsync($"/api/v1/offers?q=Pagination&sort=price&limit=2&cursor={cursor}")).ReadAsync<JsonElement>();
        Assert.Single(second.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextCursor").ValueKind);

        await ProblemAssert.HasFieldErrorAsync(await anonymous.GetAsync("/api/v1/offers?cursor=abc"), "cursor", "INVALID");
    }

    [Fact]
    public async Task An_offer_needs_an_active_profile_one_of_its_services_and_a_coherent_price()
    {
        var client = _api.Authorized(await _api.ProviderAsync(Plumbing));
        var plumbing = await _api.CategoryAsync(Plumbing);

        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync("Travaux/Peinture"), title = "Peinture", description = "Murs", type = "Service",
            modality = "ADomicile", pricingMode = "SurDevis",
        }), "categoryId", "NOT_ALLOWED");
        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = plumbing, title = "Sans prix", description = "?", type = "Service", modality = "ADomicile", pricingMode = "Fixe",
        }), "price", "REQUIRED");
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync("Travaux"), title = "Racine", description = "?", type = "Service", modality = "ADomicile", pricingMode = "SurDevis",
        }), HttpStatusCode.UnprocessableEntity, "CATEGORY_NOT_LEAF");

        var client2 = _api.Authorized(await _api.SignUpAsync());
        await ProblemAssert.IsAsync(await client2.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = plumbing, title = "Pas prestataire", description = "?", type = "Service", modality = "ADomicile", pricingMode = "SurDevis",
        }), HttpStatusCode.NotFound, "PROFILE_NOT_FOUND");
        await ProblemAssert.IsAsync(await _api.CreateClient().PostAsJsonAsync("/api/v1/offers", new { }), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task Only_the_owner_changes_an_offer_and_a_change_keeps_the_other_fields()
    {
        var owner = _api.Authorized(await _api.ProviderAsync(Plumbing));
        var offer = await CreateServiceAsync(owner);
        var id = offer.GetProperty("id").GetString();

        var changed = await (await owner.PatchAsJsonAsync($"/api/v1/offers/{id}", new { title = "Nouveau titre", pricingMode = "SurDevis", price = (object?)null })).ReadAsync<JsonElement>();
        Assert.Equal("Nouveau titre", changed.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, changed.GetProperty("price").ValueKind);
        Assert.Equal("ADomicile", changed.GetProperty("modality").GetString());

        var other = _api.Authorized(await _api.ProviderAsync(Plumbing));
        await ProblemAssert.IsAsync(await other.PatchAsJsonAsync($"/api/v1/offers/{id}", new { title = "Volé" }), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.IsAsync(await other.PostAsync($"/api/v1/offers/{id}/publish", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.IsAsync(await owner.PostAsync($"/api/v1/offers/{id}/deactivate", null), HttpStatusCode.Conflict, "INVALID_TRANSITION");
    }

    [Fact]
    public async Task A_good_needs_an_available_article_to_be_published_and_found()
    {
        var client = _api.Authorized(await _api.ProviderAsync(Flea));
        var response = await client.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Flea), title = "Lot de vaisselle", description = "Assiettes et verres.", type = "Bien",
            modality = "EnLocal", pricingMode = "Fixe", price = new { amount = 5000, currency = "XAF" },
            handoverModes = new[] { "RetraitClient", "LivraisonVendeur" }, deliveryFee = new { amount = 1000, currency = "XAF" },
        });
        var offer = (await response.ReadAsync<JsonElement>())!;
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = offer.GetProperty("id").GetString();
        await ProblemAssert.IsAsync(await client.PostAsync($"/api/v1/offers/{id}/publish", null), HttpStatusCode.UnprocessableEntity, "OFFER_INCOMPLETE");

        var item = await (await client.PostAsJsonAsync($"/api/v1/offers/{id}/items", new { designation = "Assiette", price = new { amount = 500, currency = "XAF" } }))
            .ReadAsync<JsonElement>();
        Assert.True(item.GetProperty("available").GetBoolean());
        await PublishAsync(client, offer);

        var anonymous = _api.CreateClient();
        Assert.Contains(id, (await (await anonymous.GetAsync("/api/v1/offers?q=vaisselle")).ReadAsync<JsonElement>()).GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("offer").GetProperty("id").GetString()));

        var itemId = item.GetProperty("id").GetString();
        var unavailable = await (await client.PatchAsJsonAsync($"/api/v1/offers/{id}/items/{itemId}", new { available = false })).ReadAsync<JsonElement>();
        Assert.False(unavailable.GetProperty("available").GetBoolean());
        Assert.Empty((await (await anonymous.GetAsync("/api/v1/offers?q=vaisselle")).ReadAsync<JsonElement>()).GetProperty("items").EnumerateArray());

        var service = await CreateServiceOfFleaProviderAsync(client);
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync($"/api/v1/offers/{service}/items", new { designation = "X", price = new { amount = 1, currency = "XAF" } }),
            HttpStatusCode.UnprocessableEntity, "OFFER_NOT_A_GOOD");
    }

    private async Task<string?> CreateServiceOfFleaProviderAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Flea), title = "Tri d'objets", description = "Je trie vos objets.", type = "Service",
            modality = "ADomicile", pricingMode = "SurDevis",
        });
        return (await response.ReadAsync<JsonElement>()).GetProperty("id").GetString();
    }

    [Fact]
    public async Task A_provider_covering_the_whole_country_waits_for_an_administrator()
    {
        var provider = await _api.ProviderAsync(Plumbing);
        var client = _api.Authorized(provider);
        (await client.PatchAsJsonAsync("/api/v1/providers/me", new { coverageMode = "Pays" })).EnsureSuccessStatusCode();
        var offer = await CreateServiceAsync(client, "Plombier national");
        Assert.Equal("EnVerification", (await PublishAsync(client, offer)).GetProperty("status").GetString());
        var id = offer.GetProperty("id").GetString();
        await ProblemAssert.IsAsync(await client.PatchAsJsonAsync($"/api/v1/offers/{id}", new { title = "x" }), HttpStatusCode.Conflict, "OFFER_LOCKED");
        await ProblemAssert.IsAsync(await _api.CreateClient().GetAsync($"/api/v1/offers/{id}"), HttpStatusCode.NotFound, "NOT_FOUND");

        var admin = await _api.SignUpAsync();
        var adminClient = _api.Authorized(admin);
        await ProblemAssert.IsAsync(await adminClient.GetAsync("/api/v1/admin/offers"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await _api.GrantAsync(admin, "offers.review");
        var waiting = await (await adminClient.GetAsync("/api/v1/admin/offers")).ReadAsync<JsonElement>();
        Assert.Contains(id, waiting.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("offer").GetProperty("id").GetString()));

        var rejected = await (await adminClient.PostAsJsonAsync($"/api/v1/admin/offers/{id}/reject", new { reason = "Photo manquante" })).ReadAsync<JsonElement>();
        Assert.Equal("Brouillon", rejected.GetProperty("status").GetString());
        Assert.Equal("Photo manquante", rejected.GetProperty("rejectionReason").GetString());
        await ProblemAssert.IsAsync(await adminClient.PostAsync($"/api/v1/admin/offers/{id}/approve", null), HttpStatusCode.Conflict, "INVALID_TRANSITION");

        await PublishAsync(client, offer);
        var approved = await (await adminClient.PostAsync($"/api/v1/admin/offers/{id}/approve", null)).ReadAsync<JsonElement>();
        Assert.Equal("Publiee", approved.GetProperty("status").GetString());
        (await _api.CreateClient().GetAsync($"/api/v1/offers/{id}")).EnsureSuccessStatusCode();

        await using var db = _api.NewContext();
        Assert.Equal(2, await db.Set<ServNova.Modules.Notifications.Domain.ActionLogEntry>().CountAsync(e => e.ObjectId == id && (e.Action == "offers.approve" || e.Action == "offers.reject")));
    }

    [Fact]
    public async Task Slots_never_overlap_and_free_ones_appear_on_the_offer()
    {
        var client = _api.Authorized(await _api.ProviderAsync(Plumbing));
        var start = _api.Clock.GetUtcNow().AddDays(1);
        var created = await client.PostAsJsonAsync("/api/v1/providers/me/slots", new { start, end = start.AddHours(2) });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var slot = await created.ReadAsync<JsonElement>();
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/providers/me/slots", new { start = start.AddHours(1), end = start.AddHours(3) }),
            HttpStatusCode.Conflict, "SLOT_OVERLAP");
        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync("/api/v1/providers/me/slots", new { start, end = start.AddHours(-1) }), "end", "OUT_OF_RANGE");

        var offer = await CreateServiceAsync(client);
        await PublishAsync(client, offer);
        var detail = await (await _api.CreateClient().GetAsync($"/api/v1/offers/{offer.GetProperty("id").GetString()}")).ReadAsync<JsonElement>();
        Assert.Equal(slot.GetProperty("id").GetString(), detail.GetProperty("freeSlots")[0].GetProperty("id").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/providers/me/slots/{slot.GetProperty("id").GetString()}")).StatusCode);
        await ProblemAssert.IsAsync(await client.DeleteAsync($"/api/v1/providers/me/slots/{slot.GetProperty("id").GetString()}"), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task A_category_with_a_published_offer_cannot_be_deactivated()
    {
        var client = _api.Authorized(await _api.ProviderAsync(Plumbing));
        await PublishAsync(client, await CreateServiceAsync(client));
        var admin = await _api.SignUpAsync();
        await _api.GrantAsync(admin, "categories.manage");
        await ProblemAssert.IsAsync(await _api.Authorized(admin).PatchAsJsonAsync($"/api/v1/admin/categories/{await _api.CategoryAsync(Plumbing)}", new { active = false }),
            HttpStatusCode.Conflict, "CATEGORY_IN_USE");
    }
}

/// <summary>Notifications (EP-109 to EP-112): only the recipient reads them.</summary>
public sealed class NotificationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_user_lists_counts_and_reads_his_own_notifications_only()
    {
        var me = await _api.SignUpAsync();
        var other = await _api.SignUpAsync();
        Guid first;
        await using (var db = _api.NewContext())
        {
            var a = new Notification(_api.Clock, me.UserId, NotificationType.CommandeRecue, "order.received", "Nouvelle commande reçue.");
            _api.Clock.Advance(TimeSpan.FromMinutes(1));
            var b = new Notification(_api.Clock, me.UserId, NotificationType.ProfilVerifie, "profile.verified", "Votre identité est vérifiée.");
            var c = new Notification(_api.Clock, other.UserId, NotificationType.CommandeRecue, "order.received", "Pas pour vous.");
            db.AddRange(a, b, c);
            await db.SaveChangesAsync();
            first = a.Id;
        }

        var client = _api.Authorized(me);
        var page = await (await client.GetAsync("/api/v1/notifications")).ReadAsync<JsonElement>();
        Assert.Equal(["ProfilVerifie", "CommandeRecue"], page.GetProperty("items").EnumerateArray().Select(n => n.GetProperty("type").GetString()));
        Assert.Equal(2, (await (await client.GetAsync("/api/v1/notifications/unread-count")).ReadAsync<JsonElement>()).GetProperty("count").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/v1/notifications/{first}/read", null)).StatusCode);
        Assert.Single((await (await client.GetAsync("/api/v1/notifications?unread=true")).ReadAsync<JsonElement>()).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/notifications/read-all", null)).StatusCode);
        Assert.Equal(0, (await (await client.GetAsync("/api/v1/notifications/unread-count")).ReadAsync<JsonElement>()).GetProperty("count").GetInt32());

        await ProblemAssert.IsAsync(await _api.Authorized(other).PostAsync($"/api/v1/notifications/{first}/read", null), HttpStatusCode.NotFound, "NOT_FOUND");
        await ProblemAssert.IsAsync(await _api.CreateClient().GetAsync("/api/v1/notifications"), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }
}
