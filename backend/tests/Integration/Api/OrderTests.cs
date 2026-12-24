using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ServNova.Integration.Tests.Api;

/// <summary>
/// Lot 3, voie A: order (EP-051 to EP-054, EP-116, EP-117), then prestation (EP-062 to EP-069, EP-118 to EP-120).
/// </summary>
public sealed class OrderTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Plumbing = "Travaux/Plomberie";
    private const string Flea = "Vente de biens/Vide-grenier";
    private static readonly DateTimeOffset Tomorrow10 = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private async Task<string> PublishedServiceAsync(HttpClient provider)
    {
        var response = await provider.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Plumbing), title = "Réparation de fuite", description = "Intervention rapide.",
            type = "Service", modality = "ADomicile", pricingMode = "Fixe", price = new { amount = 15000, currency = "XAF" },
        });
        var id = (await response.ReadAsync<JsonElement>()).GetProperty("id").GetString()!;
        (await provider.PostAsync($"/api/v1/offers/{id}/publish", null)).EnsureSuccessStatusCode();
        return id;
    }

    private async Task<(string Offer, string Item)> PublishedGoodAsync(HttpClient provider)
    {
        var response = await provider.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Flea), title = "Lot de vaisselle", description = "Assiettes et verres.", type = "Bien",
            modality = "EnLocal", pricingMode = "Fixe", price = new { amount = 5000, currency = "XAF" },
            handoverModes = new[] { "RetraitClient" },
        });
        var id = (await response.ReadAsync<JsonElement>()).GetProperty("id").GetString()!;
        var item = await (await provider.PostAsJsonAsync($"/api/v1/offers/{id}/items", new { designation = "Assiette", price = new { amount = 500, currency = "XAF" } }))
            .ReadAsync<JsonElement>();
        (await provider.PostAsync($"/api/v1/offers/{id}/publish", null)).EnsureSuccessStatusCode();
        return (id, item.GetProperty("id").GetString()!);
    }

    private static Task<HttpResponseMessage> OrderAsync(HttpClient client, string offerId, object body, string? key = null)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/offers/{offerId}/orders") { Content = JsonContent.Create(body) };
        message.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return client.SendAsync(message);
    }

    private Guid _brazzaville;

    private async Task<object> ServiceOrderAsync()
    {
        if (_brazzaville == Guid.Empty)
            _brazzaville = await _api.CityAsync("Brazzaville");
        return new { address = "12 rue Mbochi, Poto-Poto", locationId = _brazzaville, plannedPaymentMode = "Especes", desiredStart = Tomorrow10, details = "Fuite sous l'évier." };
    }

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode}: {body}");
        return JsonElement.Parse(body);
    }

    private static object Terms(long? deposit = null) => new
    {
        price = new { amount = 15000, currency = "XAF" },
        deposit = deposit is { } d ? new { amount = d, currency = "XAF" } : null,
        delay = "2 h", startDate = Tomorrow10.AddMinutes(30), description = "Remplacement du joint et du siphon.",
    };

    /// <summary>A provider with a published service and a slot tomorrow 10:00-12:00, a client with a pending order.</summary>
    private Session _provider = null!;
    private Session _client = null!;

    /// <summary>Moves the clock and signs both parties in again (the access token lasts 15 min).</summary>
    private async Task<(HttpClient Provider, HttpClient Client)> LaterAsync(TimeSpan by)
    {
        _api.Clock.Advance(by);
        return (await _api.SignInAsync(_provider), await _api.SignInAsync(_client));
    }

    private async Task<bool> SlotReservedAsync()
    {
        await using var db = _api.NewContext();
        return (await db.Slots.SingleAsync(s => s.ProviderId == _provider.UserId)).State == ServNova.Modules.Catalog.Domain.SlotState.Reserve;
    }

    private async Task<(HttpClient Provider, HttpClient Client, string Offer, JsonElement Order)> PendingOrderAsync()
    {
        _provider = await _api.ProviderAsync(Plumbing);
        var provider = _api.Authorized(_provider);
        var offer = await PublishedServiceAsync(provider);
        await OkAsync(await provider.PostAsJsonAsync("/api/v1/providers/me/slots", new { start = Tomorrow10, end = Tomorrow10.AddHours(2) }), HttpStatusCode.Created);
        _client = await _api.SignUpAsync();
        var client = _api.Authorized(_client);
        var order = await OkAsync(await OrderAsync(client, offer, await ServiceOrderAsync()), HttpStatusCode.Created);
        return (provider, client, offer, order);
    }

    private async Task<(HttpClient Provider, HttpClient Client, string Prestation)> PlannedPrestationAsync(long? deposit = null)
    {
        var (provider, client, _, order) = await PendingOrderAsync();
        var prestation = await OkAsync(await provider.PostAsJsonAsync($"/api/v1/orders/{order.GetProperty("id")}/accept", Terms(deposit)), HttpStatusCode.Created);
        var id = prestation.GetProperty("id").GetString()!;
        Assert.Equal("Planifiee", (await OkAsync(await client.PostAsync($"/api/v1/prestations/{id}/conditions/accept", null))).GetProperty("status").GetString());
        return (provider, client, id);
    }

    [Fact]
    public async Task Voie_A_goes_from_the_order_to_the_validated_prestation()
    {
        var (provider, client, _, order) = await PendingOrderAsync();
        Assert.Equal("EnAttente", order.GetProperty("status").GetString());
        Assert.StartsWith("CMD-2026-", order.GetProperty("reference").GetString(), StringComparison.Ordinal);
        Assert.Equal("Especes", order.GetProperty("plannedPaymentMode").GetString());
        var orderId = order.GetProperty("id").GetString();

        // Before accepting, the provider sees the order but not the precise address.
        var received = await OkAsync(await provider.GetAsync("/api/v1/orders?role=provider"));
        var seen = Assert.Single(received.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, seen.GetProperty("address").ValueKind);
        var notifications = await OkAsync(await provider.GetAsync("/api/v1/notifications"));
        Assert.Contains(notifications.GetProperty("items").EnumerateArray(), n => n.GetProperty("type").GetString() == "CommandeRecue"
            && n.GetProperty("content").GetString()!.Contains(" h.", StringComparison.Ordinal));

        var prestation = await OkAsync(await provider.PostAsJsonAsync($"/api/v1/orders/{orderId}/accept", Terms()), HttpStatusCode.Created);
        Assert.Equal("EnAttenteDeValidation", prestation.GetProperty("status").GetString());
        Assert.Equal(15000, prestation.GetProperty("terms").GetProperty("price").GetProperty("amount").GetInt64());
        var id = prestation.GetProperty("id").GetString();
        Assert.Equal("12 rue Mbochi, Poto-Poto", (await OkAsync(await provider.GetAsync($"/api/v1/orders/{orderId}"))).GetProperty("address").GetString());

        await OkAsync(await client.PostAsync($"/api/v1/prestations/{id}/conditions/accept", null));
        await ProblemAssert.IsAsync(await provider.PostAsync($"/api/v1/prestations/{id}/start", null), HttpStatusCode.Conflict, "START_NOT_REACHED");

        (provider, client) = await LaterAsync(TimeSpan.FromHours(26));
        Assert.Equal("EnCours", (await OkAsync(await provider.PostAsync($"/api/v1/prestations/{id}/start", null))).GetProperty("status").GetString());
        await ProblemAssert.IsAsync(await provider.PostAsync($"/api/v1/prestations/{id}/complete", null), HttpStatusCode.UnprocessableEntity, "EVIDENCE_REQUIRED");

        await OkAsync(await provider.PostAsJsonAsync($"/api/v1/prestations/{id}/evidence", new { type = "Lien", url = "https://exemple.cg/photo-joint", description = "Joint posé" }), HttpStatusCode.Created);
        var completed = await OkAsync(await provider.PostAsync($"/api/v1/prestations/{id}/complete", null));
        Assert.Equal("Terminee", completed.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, completed.GetProperty("validationDeadline").ValueKind);
        Assert.Single((await OkAsync(await client.GetAsync($"/api/v1/prestations/{id}/evidence"))).EnumerateArray());

        await ProblemAssert.IsAsync(await provider.PostAsync($"/api/v1/prestations/{id}/validate", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal("Validee", (await OkAsync(await client.PostAsync($"/api/v1/prestations/{id}/validate", null))).GetProperty("status").GetString());

        var history = (await OkAsync(await client.GetAsync($"/api/v1/prestations/{id}/history"))).EnumerateArray()
            .Select(h => h.GetProperty("to").GetString()).ToList();
        Assert.Equal(["EnAttente", "Acceptee", "EnAttenteDeValidation", "Planifiee", "EnCours", "Terminee", "Validee"], history);
        var mine = await OkAsync(await client.GetAsync("/api/v1/prestations"));
        Assert.Equal("Validee", Assert.Single(mine.GetProperty("items").EnumerateArray()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task The_idempotency_key_is_required_replays_the_same_answer_and_refuses_another_body()
    {
        var provider = _api.Authorized(await _api.ProviderAsync(Plumbing));
        var offer = await PublishedServiceAsync(provider);
        var client = _api.Authorized(await _api.SignUpAsync());

        var noKey = await client.PostAsJsonAsync($"/api/v1/offers/{offer}/orders", await ServiceOrderAsync());
        await ProblemAssert.HasFieldErrorAsync(noKey, "Idempotency-Key", "REQUIRED");

        var key = Guid.NewGuid().ToString();
        var first = await OkAsync(await OrderAsync(client, offer, await ServiceOrderAsync(), key), HttpStatusCode.Created);
        var again = await OkAsync(await OrderAsync(client, offer, await ServiceOrderAsync(), key), HttpStatusCode.Created);
        Assert.Equal(first.GetProperty("id").GetString(), again.GetProperty("id").GetString());
        await ProblemAssert.IsAsync(await OrderAsync(client, offer, new { address = "Ailleurs", plannedPaymentMode = "Especes" }, key),
            HttpStatusCode.UnprocessableEntity, "IDEMPOTENCY_KEY_REUSED");

        await using var db = _api.NewContext();
        Assert.Equal(1, await db.Set<ServNova.Modules.Matching.Domain.Order>().CountAsync(o => o.ClientId != Guid.Empty && o.OfferId == Guid.Parse(offer)));
    }

    [Fact]
    public async Task An_order_is_refused_on_its_own_offer_without_address_or_on_an_unknown_offer()
    {
        var session = await _api.ProviderAsync(Plumbing);
        var provider = _api.Authorized(session);
        var offer = await PublishedServiceAsync(provider);
        await ProblemAssert.IsAsync(await OrderAsync(provider, offer, await ServiceOrderAsync()), HttpStatusCode.Forbidden, "OWN_OFFER");

        var client = _api.Authorized(await _api.SignUpAsync());
        await ProblemAssert.IsAsync(await OrderAsync(client, offer, new { plannedPaymentMode = "Especes" }), HttpStatusCode.UnprocessableEntity, "ADDRESS_REQUIRED");
        await ProblemAssert.IsAsync(await OrderAsync(client, Guid.NewGuid().ToString(), await ServiceOrderAsync()), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task A_goods_order_needs_available_articles_and_an_offered_handover()
    {
        var provider = _api.Authorized(await _api.ProviderAsync(Flea));
        var (offer, item) = await PublishedGoodAsync(provider);
        var client = _api.Authorized(await _api.SignUpAsync());

        await ProblemAssert.HasFieldErrorAsync(await OrderAsync(client, offer, new { handoverMode = "RetraitClient", plannedPaymentMode = "Especes" }), "items", "REQUIRED");
        await ProblemAssert.HasFieldErrorAsync(
            await OrderAsync(client, offer, new { items = new[] { new { itemId = item, quantity = 2 } }, handoverMode = "LivraisonVendeur", address = "Moungali", plannedPaymentMode = "Especes" }),
            "handoverMode", "NOT_ALLOWED");
        await ProblemAssert.HasFieldErrorAsync(
            await OrderAsync(client, offer, new { items = new[] { new { itemId = Guid.NewGuid(), quantity = 1 } }, handoverMode = "RetraitClient", plannedPaymentMode = "Especes" }),
            "items.itemId", "INVALID");
        var sold = await (await provider.PostAsJsonAsync($"/api/v1/offers/{offer}/items", new { designation = "Plat", price = new { amount = 2000, currency = "XAF" } })).ReadAsync<JsonElement>();
        (await provider.PatchAsJsonAsync($"/api/v1/offers/{offer}/items/{sold.GetProperty("id")}", new { available = false })).EnsureSuccessStatusCode();
        await ProblemAssert.IsAsync(
            await OrderAsync(client, offer, new { items = new[] { new { itemId = sold.GetProperty("id").GetString(), quantity = 1 } }, handoverMode = "RetraitClient", plannedPaymentMode = "Especes" }),
            HttpStatusCode.Conflict, "ITEM_UNAVAILABLE");

        var order = await OkAsync(await OrderAsync(client, offer, new { items = new[] { new { itemId = item, quantity = 3 } }, handoverMode = "RetraitClient", plannedPaymentMode = "MobileMoney" }), HttpStatusCode.Created);
        Assert.Equal(1500, order.GetProperty("linesTotal").GetProperty("amount").GetInt64());
        Assert.Equal("Assiette", Assert.Single(order.GetProperty("lines").EnumerateArray()).GetProperty("designation").GetString());
    }

    [Fact]
    public async Task Only_the_parties_see_an_order_and_each_acts_in_their_role()
    {
        var (provider, client, _, order) = await PendingOrderAsync();
        var id = order.GetProperty("id").GetString();
        var stranger = _api.Authorized(await _api.SignUpAsync());

        await ProblemAssert.IsAsync(await stranger.GetAsync($"/api/v1/orders/{id}"), HttpStatusCode.NotFound, "NOT_FOUND");
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync($"/api/v1/orders/{id}/accept", Terms()), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.HasFieldErrorAsync(await provider.PostAsJsonAsync($"/api/v1/orders/{id}/decline", new { reason = "" }), "reason", "REQUIRED");

        var declined = await OkAsync(await provider.PostAsJsonAsync($"/api/v1/orders/{id}/decline", new { reason = "Pas disponible cette semaine." }));
        Assert.Equal("Annulee", declined.GetProperty("status").GetString());
        await ProblemAssert.IsAsync(await client.PostAsync($"/api/v1/orders/{id}/cancel", null), HttpStatusCode.Conflict, "INVALID_TRANSITION");
        var notifications = await OkAsync(await client.GetAsync("/api/v1/notifications"));
        Assert.Contains(notifications.GetProperty("items").EnumerateArray(), n => n.GetProperty("type").GetString() == "CommandeRefusee");
    }

    [Fact]
    public async Task An_unanswered_order_expires_and_can_no_longer_be_accepted()
    {
        var (provider, client, _, order) = await PendingOrderAsync();
        var id = order.GetProperty("id").GetString();
        (provider, client) = await LaterAsync(TimeSpan.FromHours(49));
        await ProblemAssert.IsAsync(await provider.PostAsJsonAsync($"/api/v1/orders/{id}/accept", Terms()), HttpStatusCode.Conflict, "RESPONSE_WINDOW_EXPIRED");

        await _api.RunTasksAsync();
        Assert.Equal("Expiree", (await OkAsync(await client.GetAsync($"/api/v1/orders/{id}"))).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Unvalidated_terms_expire_and_revoke_the_prestation()
    {
        var (provider, client, _, order) = await PendingOrderAsync();
        var prestation = await OkAsync(await provider.PostAsJsonAsync($"/api/v1/orders/{order.GetProperty("id")}/accept", Terms()), HttpStatusCode.Created);
        var id = prestation.GetProperty("id").GetString();

        (_, client) = await LaterAsync(TimeSpan.FromHours(49)); // delaiValidationConditions: 48 h
        await _api.RunTasksAsync();
        Assert.Equal("Revoquee", (await OkAsync(await client.GetAsync($"/api/v1/prestations/{id}"))).GetProperty("status").GetString());
        await ProblemAssert.IsAsync(await client.PostAsync($"/api/v1/prestations/{id}/conditions/accept", null), HttpStatusCode.Conflict, "INVALID_TRANSITION");
    }

    [Fact]
    public async Task A_deposit_blocks_the_start_until_it_is_confirmed()
    {
        var (_, _, id) = await PlannedPrestationAsync(deposit: 5000);
        var (provider, _) = await LaterAsync(TimeSpan.FromHours(26));
        await ProblemAssert.IsAsync(await provider.PostAsync($"/api/v1/prestations/{id}/start", null), HttpStatusCode.Conflict, "DEPOSIT_NOT_CONFIRMED");
    }

    [Fact]
    public async Task Revoking_frees_the_slot_for_another_order()
    {
        var (provider, client, id) = await PlannedPrestationAsync();
        Assert.True(await SlotReservedAsync());

        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync($"/api/v1/prestations/{id}/revoke", new { reason = "" }), "reason", "REQUIRED");
        Assert.Equal("Revoquee", (await OkAsync(await client.PostAsJsonAsync($"/api/v1/prestations/{id}/revoke", new { reason = "Problème réglé entre-temps." }))).GetProperty("status").GetString());
        Assert.False(await SlotReservedAsync());
    }

    [Fact]
    public async Task A_stale_version_is_refused_and_the_history_cannot_be_changed()
    {
        var (provider, client, id) = await PlannedPrestationAsync();
        var read = await client.GetAsync($"/api/v1/prestations/{id}");
        var etag = read.Headers.ETag;
        Assert.NotNull(etag);

        var stale = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/prestations/{id}/revoke") { Content = JsonContent.Create(new { reason = "Annulé." }) };
        stale.Headers.IfMatch.Add(new EntityTagHeaderValue("\"0\""));
        await ProblemAssert.IsAsync(await provider.SendAsync(stale), HttpStatusCode.PreconditionFailed, "VERSION_CONFLICT");

        await using var db = _api.NewContext();
        var error = await Assert.ThrowsAnyAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE transactions.status_history SET reason = 'changed'"));
        Assert.Contains("append-only", error.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Evidence_must_be_a_file_of_the_author_and_the_other_party_can_read_it()
    {
        var (_, _, id) = await PlannedPrestationAsync();
        var (provider, client) = await LaterAsync(TimeSpan.FromHours(26));
        await OkAsync(await provider.PostAsync($"/api/v1/prestations/{id}/start", null));

        var file = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 1, 2, 3, 4]);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var form = new MultipartFormDataContent { { new StringContent("Justificatif"), "purpose" }, { file, "file", "joint.png" } };
        var fileId = (await OkAsync(await provider.PostAsync("/api/v1/files", form), HttpStatusCode.Created)).GetProperty("fileId").GetString();

        await ProblemAssert.IsAsync(await client.PostAsJsonAsync($"/api/v1/prestations/{id}/evidence", new { type = "Photo", fileId }), HttpStatusCode.Forbidden, "FILE_NOT_OWNED");
        await OkAsync(await provider.PostAsJsonAsync($"/api/v1/prestations/{id}/evidence", new { type = "Photo", fileId }), HttpStatusCode.Created);
        var link = await OkAsync(await client.GetAsync($"/api/v1/files/{fileId}/url"));
        Assert.False(string.IsNullOrEmpty(link.GetProperty("url").GetString()));
    }

    [Fact]
    public async Task After_a_client_revocation_the_provider_proposes_to_resume_and_the_client_orders_again()
    {
        var (provider, client, id) = await PlannedPrestationAsync();
        await OkAsync(await client.PostAsJsonAsync($"/api/v1/prestations/{id}/revoke", new { reason = "Empêchement." }));

        await ProblemAssert.IsAsync(await client.PostAsync($"/api/v1/prestations/{id}/resume-proposal", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        var proposed = await OkAsync(await provider.PostAsync($"/api/v1/prestations/{id}/resume-proposal", null));
        Assert.Equal("Revoquee", proposed.GetProperty("status").GetString());
        Assert.Equal("client", proposed.GetProperty("revokedBy").GetString());
        Assert.NotEqual(JsonValueKind.Null, proposed.GetProperty("resumeProposedAt").ValueKind);
        await ProblemAssert.IsAsync(await provider.PostAsync($"/api/v1/prestations/{id}/resume-proposal", null), HttpStatusCode.Conflict, "RESUME_ALREADY_PROPOSED");

        var notifications = await OkAsync(await client.GetAsync("/api/v1/notifications"));
        Assert.Contains(notifications.GetProperty("items").EnumerateArray(), n => n.GetProperty("type").GetString() == "RepriseProposee");

        var offer = (await OkAsync(await client.GetAsync($"/api/v1/prestations/{id}"))).GetProperty("orderId").GetString();
        var first = await OkAsync(await client.GetAsync($"/api/v1/orders/{offer}"));
        var body = new { address = "12 rue Mbochi, Poto-Poto", locationId = _brazzaville, plannedPaymentMode = "Especes", desiredStart = Tomorrow10, resumesPrestationId = id };
        var order = await OkAsync(await OrderAsync(client, first.GetProperty("offerId").GetString()!, body), HttpStatusCode.Created);
        Assert.Equal(id, order.GetProperty("resumesPrestationId").GetString());

        var stranger = _api.Authorized(await _api.SignUpAsync());
        await ProblemAssert.HasFieldErrorAsync(await OrderAsync(stranger, first.GetProperty("offerId").GetString()!, body), "resumesPrestationId", "INVALID");
    }

    [Fact]
    public async Task A_provider_cannot_propose_to_resume_what_they_revoked()
    {
        var (provider, _, id) = await PlannedPrestationAsync();
        var revoked = await OkAsync(await provider.PostAsJsonAsync($"/api/v1/prestations/{id}/revoke", new { reason = "Indisponible." }));
        Assert.Equal("provider", revoked.GetProperty("revokedBy").GetString());
        await ProblemAssert.IsAsync(await provider.PostAsync($"/api/v1/prestations/{id}/resume-proposal", null), HttpStatusCode.Conflict, "RESUME_NOT_ALLOWED");
    }

    private static async Task<string> UploadAsync(HttpClient http, string purpose)
    {
        var file = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 1, 2, 3, 4]);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var form = new MultipartFormDataContent { { new StringContent(purpose), "purpose" }, { file, "file", "article.png" } };
        return (await OkAsync(await http.PostAsync("/api/v1/files", form), HttpStatusCode.Created)).GetProperty("fileId").GetString()!;
    }

    [Fact]
    public async Task Article_photos_make_the_gallery_and_the_cover_of_the_offer()
    {
        _provider = await _api.ProviderAsync(Flea);
        var provider = _api.Authorized(_provider);
        var (offer, item) = await PublishedGoodAsync(provider);
        var other = _api.Authorized(await _api.SignUpAsync());

        await ProblemAssert.IsAsync(await provider.PatchAsJsonAsync($"/api/v1/offers/{offer}/items/{item}", new { photoFileId = await UploadAsync(other, "PhotoArticle") }),
            HttpStatusCode.Forbidden, "FILE_NOT_OWNED");
        await ProblemAssert.HasFieldErrorAsync(await provider.PatchAsJsonAsync($"/api/v1/offers/{offer}/items/{item}", new { photoFileId = await UploadAsync(provider, "Justificatif") }),
            "photoFileId", "NOT_ALLOWED");

        var photo = await UploadAsync(provider, "PhotoArticle");
        Assert.NotEqual(JsonValueKind.Null, (await OkAsync(await provider.PatchAsJsonAsync($"/api/v1/offers/{offer}/items/{item}", new { photoFileId = photo })))
            .GetProperty("photoUrl").ValueKind);
        await OkAsync(await provider.PostAsJsonAsync($"/api/v1/offers/{offer}/items",
            new { designation = "Verre", price = new { amount = 300, currency = "XAF" }, available = false, photoFileId = await UploadAsync(provider, "PhotoArticle") }), HttpStatusCode.Created);

        var anonymous = _api.CreateClient();
        var detail = await OkAsync(await anonymous.GetAsync($"/api/v1/offers/{offer}"));
        Assert.Equal(2, detail.GetProperty("offer").GetProperty("photoUrls").GetArrayLength());
        var cover = detail.GetProperty("offer").GetProperty("photoUrl").GetString()!;
        Assert.Equal(cover, detail.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("designation").GetString() == "Assiette").GetProperty("photoUrl").GetString());
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync(cover)).StatusCode);

        var search = await OkAsync(await anonymous.GetAsync("/api/v1/offers?q=vaisselle"));
        Assert.NotEqual(JsonValueKind.Null, search.GetProperty("items")[0].GetProperty("offer").GetProperty("photoUrl").ValueKind);

        await OkAsync(await provider.PatchAsJsonAsync($"/api/v1/offers/{offer}/items/{item}", new { photoFileId = (string?)null }));
        Assert.Single((await OkAsync(await anonymous.GetAsync($"/api/v1/offers/{offer}"))).GetProperty("offer").GetProperty("photoUrls").EnumerateArray());
    }
}
