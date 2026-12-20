using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ServNova.Integration.Tests.Api;

/// <summary>
/// Lot 7 (D60, D78): delivery by ServNova of a sale. The seller declares the article ready (EP-098), the couriers whose
/// coverage contains the pickup locality see it (EP-099), the first takes it (EP-100), picks it up (EP-101), brings it
/// (EP-102) and confirms with the client's code (EP-097, EP-103); the sale can then be completed.
/// </summary>
public sealed class DeliveryTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Flea = "Vente de biens/Vide-grenier";
    private ApiHost _api = null!;
    private Session _provider = null!;
    private Session _client = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonElement.Parse(body);
    }

    private Session _courier = null!;

    private async Task<HttpClient> CourierAsync(string city = "Brazzaville")
    {
        var session = await _api.SignUpAsync(displayName: "Jules Livreur");
        _courier ??= session;
        var http = _api.Authorized(session);
        await OkAsync(await http.PostAsJsonAsync("/api/v1/users/me/courier", new { locationId = await _api.CityAsync(city), coverageMode = "Ville" }),
            HttpStatusCode.Created);
        return http;
    }

    /// <summary>A sale delivered by ServNova, accepted, terms validated and started: the seller can declare it ready.</summary>
    private async Task<(HttpClient Provider, HttpClient Client, string Prestation)> RunningSaleAsync()
    {
        _provider = await _api.ProviderAsync(Flea);
        var provider = _api.Authorized(_provider);
        var created = await OkAsync(await provider.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Flea), title = "Lot de vaisselle", description = "Assiettes et verres.", type = "Bien",
            modality = "EnLocal", pricingMode = "Fixe", price = new { amount = 5000, currency = "XAF" }, handoverModes = new[] { "LivraisonPlateforme" },
        }), HttpStatusCode.Created);
        var offer = created.GetProperty("id").GetString()!;
        var item = await OkAsync(await provider.PostAsJsonAsync($"/api/v1/offers/{offer}/items", new { designation = "Assiette", price = new { amount = 500, currency = "XAF" } }),
            HttpStatusCode.Created);
        await OkAsync(await provider.PostAsync($"/api/v1/offers/{offer}/publish", null));
        // The platform fee is shown on the offer before ordering (D78).
        var fee = (await OkAsync(await provider.GetAsync($"/api/v1/offers/{offer}"))).GetProperty("offer").GetProperty("platformDeliveryFee");
        Assert.Equal(1500, fee.GetProperty("amount").GetInt64());

        _client = await _api.SignUpAsync(displayName: "Awa Cliente");
        var client = _api.Authorized(_client);
        var message = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/offers/{offer}/orders")
        {
            Content = JsonContent.Create(new
            {
                items = new[] { new { itemId = item.GetProperty("id").GetString(), quantity = 4 } }, handoverMode = "LivraisonPlateforme",
                address = "12 rue Mbochi, Poto-Poto", locationId = await _api.CityAsync("Brazzaville"), plannedPaymentMode = "Especes",
            }),
        };
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var order = await OkAsync(await client.SendAsync(message), HttpStatusCode.Created);
        var prestation = await OkAsync(await provider.PostAsJsonAsync($"/api/v1/orders/{order.GetProperty("id")}/accept", new
        {
            price = new { amount = 2000, currency = "XAF" }, description = "Quatre assiettes.",
        }), HttpStatusCode.Created);
        var id = prestation.GetProperty("id").GetString()!;
        // D60: the flat fee of the zone (fraisLivraisonParVille), not a fee chosen by the seller.
        Assert.Equal(1500, prestation.GetProperty("terms").GetProperty("deliveryFee").GetProperty("amount").GetInt64());
        await OkAsync(await client.PostAsync($"/api/v1/prestations/{id}/conditions/accept", null));
        await OkAsync(await provider.PostAsync($"/api/v1/prestations/{id}/start", null));
        return (provider, client, id);
    }

    [Fact]
    public async Task A_sale_is_delivered_by_the_first_courier_and_confirmed_with_the_clients_code()
    {
        var courier = await CourierAsync();
        var other = await CourierAsync();
        var far = await CourierAsync("Pointe-Noire");
        var (provider, client, id) = await RunningSaleAsync();

        // Nothing to deliver before the seller says the article is ready.
        await ProblemAssert.IsAsync(await provider.PostAsync($"/api/v1/prestations/{id}/complete", null), HttpStatusCode.UnprocessableEntity, "EVIDENCE_REQUIRED");
        await ProblemAssert.IsAsync(await client.GetAsync($"/api/v1/prestations/{id}/delivery-code"), HttpStatusCode.NotFound, "NOT_A_DELIVERY");
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync($"/api/v1/prestations/{id}/ready", new { }), HttpStatusCode.Forbidden, "FORBIDDEN");

        var ready = await OkAsync(await provider.PostAsJsonAsync($"/api/v1/prestations/{id}/ready", new { pickupNote = "Atelier Test, marché Total" }), HttpStatusCode.Created);
        Assert.Equal("EnAttenteLivreur", ready.GetProperty("status").GetString());
        Assert.Equal(1500, ready.GetProperty("fee").GetProperty("amount").GetInt64());

        // Couriers of Brazzaville see it, without the client's address; the one of Pointe-Noire does not.
        var available = await OkAsync(await courier.GetAsync("/api/v1/deliveries/available"));
        var seen = Assert.Single(available.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, seen.GetProperty("dropoffPoint").ValueKind);
        Assert.Equal("Brazzaville", seen.GetProperty("dropoffLocation").GetString());
        Assert.DoesNotContain("Awa", seen.GetRawText(), StringComparison.Ordinal);
        Assert.Empty((await OkAsync(await far.GetAsync("/api/v1/deliveries/available"))).GetProperty("items").EnumerateArray());
        Assert.Contains((await OkAsync(await courier.GetAsync("/api/v1/notifications"))).GetProperty("items").EnumerateArray(),
            n => n.GetProperty("type").GetString() == "LivraisonDisponible");
        await ProblemAssert.IsAsync(await client.GetAsync("/api/v1/deliveries/available"), HttpStatusCode.Forbidden, "FORBIDDEN");

        // The first who accepts takes it.
        var deliveryId = seen.GetProperty("id").GetString()!;
        var claimed = await OkAsync(await courier.PostAsync($"/api/v1/deliveries/{deliveryId}/claim", null));
        Assert.Equal("PriseEnCharge", claimed.GetProperty("status").GetString());
        Assert.Equal("12 rue Mbochi, Poto-Poto", claimed.GetProperty("dropoffPoint").GetString());
        await ProblemAssert.IsAsync(await other.PostAsync($"/api/v1/deliveries/{deliveryId}/claim", null), HttpStatusCode.Conflict, "ALREADY_CLAIMED");
        Assert.Empty((await OkAsync(await other.GetAsync("/api/v1/deliveries/available"))).GetProperty("items").EnumerateArray());
        await ProblemAssert.IsAsync(await courier.PostAsync($"/api/v1/deliveries/{deliveryId}/deliver", null), HttpStatusCode.Conflict, "INVALID_TRANSITION");
        await ProblemAssert.IsAsync(await other.PostAsync($"/api/v1/deliveries/{deliveryId}/pickup", null), HttpStatusCode.NotFound, "NOT_FOUND");

        // The parties follow it in the prestation, with the courier's name only.
        var seenByClient = await OkAsync(await client.GetAsync($"/api/v1/prestations/{id}"));
        Assert.Equal("Jules Livreur", seenByClient.GetProperty("delivery").GetProperty("courierName").GetString());

        await OkAsync(await courier.PostAsync($"/api/v1/deliveries/{deliveryId}/pickup", null));
        await OkAsync(await courier.PostAsync($"/api/v1/deliveries/{deliveryId}/deliver", null));

        // The code: the client reads it, the courier types it; a wrong code counts.
        var code = (await OkAsync(await client.GetAsync($"/api/v1/prestations/{id}/delivery-code"))).GetProperty("code").GetString()!;
        Assert.Matches("^[0-9]{6}$", code);
        await ProblemAssert.IsAsync(await provider.GetAsync($"/api/v1/prestations/{id}/delivery-code"), HttpStatusCode.Forbidden, "FORBIDDEN");
        var wrong = code == "000000" ? "111111" : "000000";
        await ProblemAssert.IsAsync(await courier.PostAsJsonAsync($"/api/v1/deliveries/{deliveryId}/confirm", new { code = wrong }), HttpStatusCode.UnprocessableEntity, "INVALID_CODE");
        Assert.Equal(4, (await OkAsync(await courier.GetAsync("/api/v1/deliveries/mine"))).GetProperty("items")[0].GetProperty("codeAttemptsLeft").GetInt32());
        await using (var db = _api.NewContext())
            Assert.DoesNotContain(await db.Deliveries.Select(d => d.CodeSalt).ToListAsync(), s => System.Text.Encoding.ASCII.GetString(s).Contains(code, StringComparison.Ordinal));

        var confirmed = await OkAsync(await courier.PostAsJsonAsync($"/api/v1/deliveries/{deliveryId}/confirm", new { code = code[..3] + " " + code[3..] }));
        Assert.Equal("Confirmee", confirmed.GetProperty("status").GetString());

        // The delivery fee is expected from the client by the courier (direct settlement, D53).
        var courierPayments = await OkAsync(await courier.GetAsync($"/api/v1/prestations/{id}/payments"));
        Assert.Equal("FraisLivraison", Assert.Single(courierPayments.EnumerateArray()).GetProperty("nature").GetString());

        // The sale can now be completed (one evidence at least).
        await OkAsync(await provider.PostAsJsonAsync($"/api/v1/prestations/{id}/evidence", new { type = "Lien", url = "https://exemple.cg/remise" }), HttpStatusCode.Created);
        Assert.Equal("Terminee", (await OkAsync(await provider.PostAsync($"/api/v1/prestations/{id}/complete", null))).GetProperty("status").GetString());
        var history = await OkAsync(await courier.GetAsync("/api/v1/deliveries/mine"));
        Assert.Equal("Confirmee", Assert.Single(history.GetProperty("items").EnumerateArray()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_delivery_nobody_takes_expires_then_is_published_again_and_a_revocation_cancels_it()
    {
        var courier = await CourierAsync();
        var (provider, client, id) = await RunningSaleAsync();
        await OkAsync(await provider.PostAsJsonAsync($"/api/v1/prestations/{id}/ready", new { }), HttpStatusCode.Created);
        await ProblemAssert.IsAsync(await provider.PostAsJsonAsync($"/api/v1/prestations/{id}/ready", new { }), HttpStatusCode.Conflict, "INVALID_TRANSITION");

        _api.Clock.Advance(TimeSpan.FromHours(25));
        await _api.RunTasksAsync();
        provider = await _api.SignInAsync(_provider);
        client = await _api.SignInAsync(_client);
        Assert.Equal("Expiree", (await OkAsync(await client.GetAsync($"/api/v1/prestations/{id}"))).GetProperty("delivery").GetProperty("status").GetString());
        Assert.Contains((await OkAsync(await provider.GetAsync("/api/v1/notifications"))).GetProperty("items").EnumerateArray(),
            n => n.GetProperty("type").GetString() == "LivraisonExpiree");

        var again = await OkAsync(await provider.PostAsJsonAsync($"/api/v1/prestations/{id}/ready", new { }), HttpStatusCode.Created);
        Assert.Equal("EnAttenteLivreur", again.GetProperty("status").GetString());
        courier = await _api.SignInAsync(_courier);
        var deliveryId = again.GetProperty("id").GetString()!;
        await OkAsync(await courier.PostAsync($"/api/v1/deliveries/{deliveryId}/claim", null));

        await OkAsync(await client.PostAsJsonAsync($"/api/v1/prestations/{id}/revoke", new { reason = "Je n'en veux plus." }));
        var mine = await OkAsync(await courier.GetAsync("/api/v1/deliveries/mine"));
        Assert.Equal("Annulee", Assert.Single(mine.GetProperty("items").EnumerateArray()).GetProperty("status").GetString());
        Assert.Contains((await OkAsync(await courier.GetAsync("/api/v1/notifications"))).GetProperty("items").EnumerateArray(),
            n => n.GetProperty("type").GetString() == "LivraisonAnnulee");
    }

    [Fact]
    public async Task Only_a_sale_delivered_by_ServNova_can_be_declared_ready()
    {
        var provider = _api.Authorized(await _api.ProviderAsync());
        var response = await provider.PostAsync($"/api/v1/prestations/{Guid.NewGuid()}/ready", null);
        await ProblemAssert.IsAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
        var notCourier = _api.Authorized(await _api.SignUpAsync());
        await ProblemAssert.IsAsync(await notCourier.PostAsync($"/api/v1/deliveries/{Guid.NewGuid()}/claim", null), HttpStatusCode.Forbidden, "FORBIDDEN");
    }
}
