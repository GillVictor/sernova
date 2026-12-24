using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ServNova.Integration.Tests.Api;

/// <summary>
/// Acceptance tests AT-01 to AT-13 (mémoire, chapter 4 section 6 and Tableau 14; scenarios in docs/recette.md).
/// Each one replays a path end to end through the HTTP API, on a new migrated database, as the mobile app and
/// the administration would; the clock is moved by the test. Four pilot families are covered: Numérique (AT-04),
/// Domicile (AT-06), Travaux (AT-03) and Vente (AT-05).
/// </summary>
public sealed class AcceptanceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Plumbing = "Travaux/Plomberie";
    private const string Web = "Services numériques/Création de sites web";
    private const string Cleaning = "Services à domicile/Ménage et repassage";
    private const string Flea = "Vente de biens/Vide-grenier";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 1, 2, 3, 4];

    private ApiHost _api = null!;
    private readonly Dictionary<Session, HttpClient> _http = [];

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    // ---- Helpers -------------------------------------------------------------------------------------------

    private HttpClient Http(Session who) => _http.TryGetValue(who, out var http) ? http : _http[who] = _api.Authorized(who);

    /// <summary>Moves the clock and signs every party in again (the access token lasts 15 minutes).</summary>
    private async Task LaterAsync(TimeSpan by)
    {
        _api.Clock.Advance(by);
        foreach (var who in _http.Keys.ToList())
            _http[who] = await _api.SignInAsync(who);
    }

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonElement.Parse(body);
    }

    private static Task<HttpResponseMessage> KeyedAsync(HttpClient http, string url, object? body)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return http.SendAsync(message);
    }

    private static object Money(long amount) => new { amount, currency = "XAF" };

    private static string Id(JsonElement element) => element.GetProperty("id").GetString()!;

    private static string Status(JsonElement element) => element.GetProperty("status").GetString()!;

    private async Task<Session> ProviderAsync(string service, string? mobileMoney = null)
    {
        var provider = await _api.ProviderAsync(service);
        if (mobileMoney is not null)
            await OkAsync(await Http(provider).PatchAsJsonAsync("/api/v1/providers/me", new { mobileMoneyOperator = "MTN", mobileMoneyNumber = mobileMoney }));
        return provider;
    }

    private async Task<string> ServiceOfferAsync(Session provider, string service, string title, string modality = "ADomicile", long price = 15000)
    {
        var created = await OkAsync(await Http(provider).PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(service), title, description = "Intervention soignée, devis gratuit.",
            type = "Service", modality, pricingMode = "Fixe", price = Money(price),
        }), HttpStatusCode.Created);
        await OkAsync(await Http(provider).PostAsync($"/api/v1/offers/{Id(created)}/publish", null));
        return Id(created);
    }

    private async Task<JsonElement> OrderAsync(Session client, string offer, string? paymentMode = "Especes", DateTimeOffset? desiredStart = null) =>
        await OkAsync(await KeyedAsync(Http(client), $"/api/v1/offers/{offer}/orders", new
        {
            address = "12 rue Mbochi, Poto-Poto", locationId = await _api.CityAsync("Brazzaville"), plannedPaymentMode = paymentMode,
            desiredStart, details = "Fuite sous l'évier de la cuisine.",
        }), HttpStatusCode.Created);

    private async Task<string> AcceptAsync(Session provider, JsonElement order, DateTimeOffset? start = null, long price = 15000, long? deposit = null) =>
        Id(await OkAsync(await Http(provider).PostAsJsonAsync($"/api/v1/orders/{Id(order)}/accept", new
        {
            price = Money(price), deposit = deposit is { } d ? Money(d) : null,
            startDate = start ?? _api.Clock.GetUtcNow().AddHours(1), description = "Remplacement du joint et du siphon.",
        }), HttpStatusCode.Created));

    /// <summary>Terms validated, started (after the start date), one evidence, completed.</summary>
    private async Task CompleteAsync(Session provider, Session client, string prestation, bool termsAccepted = false)
    {
        if (!termsAccepted)
            Assert.Equal("Planifiee", Status(await OkAsync(await Http(client).PostAsync($"/api/v1/prestations/{prestation}/conditions/accept", null))));
        await LaterAsync(TimeSpan.FromHours(2));
        Assert.Equal("EnCours", Status(await OkAsync(await Http(provider).PostAsync($"/api/v1/prestations/{prestation}/start", null))));
        await OkAsync(await Http(provider).PostAsJsonAsync($"/api/v1/prestations/{prestation}/evidence", new { type = "Lien", url = "https://exemple.cg/travail-fini" }),
            HttpStatusCode.Created);
        Assert.Equal("Terminee", Status(await OkAsync(await Http(provider).PostAsync($"/api/v1/prestations/{prestation}/complete", null))));
    }

    private async Task<JsonElement> PaymentAsync(Session who, string prestation, string nature) =>
        (await OkAsync(await Http(who).GetAsync($"/api/v1/prestations/{prestation}/payments")))
            .EnumerateArray().Single(p => p.GetProperty("nature").GetString() == nature);

    /// <summary>The payer declares (cash unless told), the beneficiary confirms.</summary>
    private async Task<JsonElement> SettleAsync(Session payer, Session beneficiary, string prestation, string nature, object? declaration = null)
    {
        var payment = Id(await PaymentAsync(payer, prestation, nature));
        Assert.Equal("Declare", Status(await OkAsync(await KeyedAsync(Http(payer), $"/api/v1/payments/{payment}/declare", declaration ?? new { mode = "Especes" }))));
        return await OkAsync(await Http(beneficiary).PostAsync($"/api/v1/payments/{payment}/confirm", null));
    }

    private async Task<List<string>> HistoryAsync(Session who, string prestation) =>
        (await OkAsync(await Http(who).GetAsync($"/api/v1/prestations/{prestation}/history"))).EnumerateArray().Select(h => h.GetProperty("to").GetString()!).ToList();

    private async Task<bool> NotifiedAsync(Session who, string type) =>
        (await OkAsync(await Http(who).GetAsync("/api/v1/notifications"))).GetProperty("items").EnumerateArray().Any(n => n.GetProperty("type").GetString() == type);

    private async Task<Session> AdminAsync(params string[] permissions)
    {
        var admin = await _api.SignUpAsync(displayName: "Admin Recette");
        await _api.GrantAsync(admin, permissions);
        return admin;
    }

    // ---- AT-01 to AT-03: accounts, catalogue, search and map ------------------------------------------------

    [Fact]
    public async Task AT01_a_user_signs_up_becomes_a_provider_with_three_services_at_most_and_keeps_a_preferred_payment_mode()
    {
        var phone = ApiHost.NewPhone();
        var awa = await _api.SignUpAsync(phone, "Awa Prestataire");
        var me = await OkAsync(await Http(awa).GetAsync("/api/v1/users/me"));
        Assert.True(me.GetProperty("user").GetProperty("phoneVerified").GetBoolean());
        Assert.DoesNotContain(ApiHost.Password, me.GetRawText(), StringComparison.Ordinal);

        var services = new[] { await _api.CategoryAsync(Plumbing), await _api.CategoryAsync("Travaux/Peinture"), await _api.CategoryAsync(Web) };
        var activation = new { businessName = "Awa Services", workLocationId = await _api.CityAsync("Brazzaville"), coverageMode = "Ville", serviceIds = services };
        await OkAsync(await Http(awa).PostAsJsonAsync("/api/v1/users/me/provider", activation), HttpStatusCode.Created);
        var four = services.Append(await _api.CategoryAsync(Flea)).ToArray();
        await ProblemAssert.IsAsync(await Http(awa).PutAsJsonAsync("/api/v1/providers/me/services", new { serviceIds = four }), HttpStatusCode.UnprocessableEntity, "SERVICE_LIMIT_EXCEEDED");

        await OkAsync(await Http(awa).PatchAsJsonAsync("/api/v1/users/me/payment-preference", new { preferredPaymentMode = "MobileMoney" }));
        var capacities = (await OkAsync(await Http(awa).GetAsync("/api/v1/users/me"))).GetProperty("capacities").EnumerateArray().Select(c => c.GetString()).ToList();
        Assert.Contains("Prestataire", capacities);
        Assert.Contains("Client", capacities);

        // The same number cannot register twice; a wrong password gets the generic answer.
        await ProblemAssert.IsAsync(await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/register",
            new { phone, password = ApiHost.Password, displayName = "Autre", language = "fr", countryCode = "CG" }), HttpStatusCode.Conflict, "PHONE_ALREADY_USED");
        await ProblemAssert.IsAsync(await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { phone, password = "Pas-le-bon-mot-2026" }),
            HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
    }

    [Fact]
    public async Task AT02_an_offer_is_refused_when_invalid_then_published_and_found_by_service_and_locality()
    {
        var provider = await ProviderAsync(Plumbing);
        await ProblemAssert.HasFieldErrorAsync(await Http(provider).PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Plumbing), title = "Sans prix", description = "x", type = "Service", modality = "ADomicile", pricingMode = "Fixe",
        }), "price", "REQUIRED");
        await ProblemAssert.HasFieldErrorAsync(await Http(provider).PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Web), title = "Site vitrine", description = "x", type = "Service", modality = "ADistance", pricingMode = "Fixe", price = Money(50000),
        }), "categoryId", "NOT_ALLOWED"); // not one of the provider's services

        var offer = await ServiceOfferAsync(provider, Plumbing, "Réparation de fuite d'eau");
        var anonymous = _api.CreateClient();
        var brazzaville = await _api.CityAsync("Brazzaville");
        var found = await OkAsync(await anonymous.GetAsync($"/api/v1/offers?categoryId={await _api.CategoryAsync("Travaux")}&locationId={brazzaville}"));
        var hit = Assert.Single(found.GetProperty("items").EnumerateArray());
        Assert.Equal(offer, hit.GetProperty("offer").GetProperty("id").GetString());
        Assert.Equal("Atelier Test", hit.GetProperty("provider").GetProperty("businessName").GetString());
        // Outside the provider's city (coverage « Ville »), the home service is not offered.
        Assert.Empty((await OkAsync(await anonymous.GetAsync($"/api/v1/offers?q=fuite&locationId={await _api.CityAsync("Pointe-Noire")}"))).GetProperty("items").EnumerateArray());
        // Another service: nothing.
        Assert.Empty((await OkAsync(await anonymous.GetAsync($"/api/v1/offers?categoryId={await _api.CategoryAsync(Web)}"))).GetProperty("items").EnumerateArray());

        var detail = await OkAsync(await anonymous.GetAsync($"/api/v1/offers/{offer}"));
        Assert.Equal("Réparation de fuite d'eau", detail.GetProperty("offer").GetProperty("title").GetString());
    }

    [Fact]
    public async Task AT03_the_map_places_providers_at_their_locality_and_the_public_profile_shows_no_contact()
    {
        var provider = await ProviderAsync(Plumbing);
        await ServiceOfferAsync(provider, Plumbing, "Réparation de fuite d'eau");
        await ServiceOfferAsync(provider, Plumbing, "Débouchage de canalisation");
        var noOffer = await ProviderAsync(Plumbing);
        var anonymous = _api.CreateClient();

        // Brazzaville and its surroundings; the providers' city point only.
        var pins = await OkAsync(await anonymous.GetAsync("/api/v1/offers/map?bbox=15.0,-4.5,15.5,-4.0"));
        var pin = Assert.Single(pins.EnumerateArray());
        Assert.Equal(provider.UserId, pin.GetProperty("providerId").GetGuid());
        Assert.Equal(2, pin.GetProperty("offerCount").GetInt32());
        Assert.Equal("Brazzaville", pin.GetProperty("city").GetString());
        await using (var db = _api.NewContext())
        {
            var city = await db.Locations.SingleAsync(l => l.City == "Brazzaville" && l.District == null);
            Assert.Equal((double)city.Latitude, pin.GetProperty("quartierPoint").GetProperty("lat").GetDouble(), 6);
        }

        Assert.DoesNotContain(noOffer.UserId.ToString(), pins.GetRawText(), StringComparison.Ordinal);
        Assert.Empty((await OkAsync(await anonymous.GetAsync("/api/v1/offers/map?bbox=11.5,-5.0,12.2,-4.5"))).EnumerateArray()); // Pointe-Noire
        Assert.Empty((await OkAsync(await anonymous.GetAsync($"/api/v1/offers/map?bbox=15.0,-4.5,15.5,-4.0&categoryId={await _api.CategoryAsync(Web)}"))).EnumerateArray());
        await ProblemAssert.HasFieldErrorAsync(await anonymous.GetAsync("/api/v1/offers/map?bbox=15.5,-4.5,15.0,-4.0"), "bbox", "OUT_OF_RANGE");
        await ProblemAssert.HasFieldErrorAsync(await anonymous.GetAsync("/api/v1/offers/map?bbox=abc"), "bbox", "INVALID");
        await ProblemAssert.HasFieldErrorAsync(await anonymous.GetAsync("/api/v1/offers/map"), "bbox", "REQUIRED");

        var profile = await OkAsync(await anonymous.GetAsync($"/api/v1/providers/{provider.UserId}"));
        Assert.DoesNotContain(provider.Phone[4..], profile.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("address", profile.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    // ---- AT-04 to AT-07: the four pilot families, voie A and voie B ----------------------------------------

    [Fact]
    public async Task AT04_travaux_voie_A_from_the_order_to_the_payment_and_the_cross_reviews()
    {
        var provider = await ProviderAsync(Plumbing);
        var offer = await ServiceOfferAsync(provider, Plumbing, "Réparation de fuite d'eau");
        var client = await _api.SignUpAsync(displayName: "Awa Cliente");

        var order = await OrderAsync(client, offer);
        Assert.Equal("EnAttente", Status(order));
        Assert.True(await NotifiedAsync(provider, "CommandeRecue"));
        var prestation = await AcceptAsync(provider, order);
        Assert.Equal("EnAttenteDeValidation", Status(await OkAsync(await Http(client).GetAsync($"/api/v1/prestations/{prestation}"))));
        await CompleteAsync(provider, client, prestation);
        Assert.Equal("Validee", Status(await OkAsync(await Http(client).PostAsync($"/api/v1/prestations/{prestation}/validate", null))));

        var confirmed = await SettleAsync(client, provider, prestation, "Solde");
        Assert.Equal("Confirme", Status(confirmed));
        Assert.Equal(15000, confirmed.GetProperty("amount").GetProperty("amount").GetInt64());
        Assert.Equal("Exoneree", confirmed.GetProperty("commission").GetProperty("status").GetString());
        Assert.Equal(750, confirmed.GetProperty("commission").GetProperty("amount").GetProperty("amount").GetInt64()); // 5 % of 15 000

        await OkAsync(await Http(client).PostAsJsonAsync($"/api/v1/prestations/{prestation}/reviews", new { rating = 5, comment = "Rapide et propre." }), HttpStatusCode.Created);
        await OkAsync(await Http(provider).PostAsJsonAsync($"/api/v1/prestations/{prestation}/reviews", new { rating = 5 }), HttpStatusCode.Created);
        Assert.Equal(5m, (await OkAsync(await _api.CreateClient().GetAsync($"/api/v1/providers/{provider.UserId}"))).GetProperty("rating").GetDecimal());
        Assert.Equal(["EnAttente", "Acceptee", "EnAttenteDeValidation", "Planifiee", "EnCours", "Terminee", "Validee"], await HistoryAsync(client, prestation));
    }

    [Fact]
    public async Task AT05_numerique_remote_offer_uses_the_preferred_mode_and_is_validated_automatically_after_72_hours()
    {
        var provider = await ProviderAsync(Web, mobileMoney: "+242061234541");
        var offer = await ServiceOfferAsync(provider, Web, "Site vitrine en une semaine", modality: "ADistance", price: 60000);
        var client = await _api.SignUpAsync();
        await OkAsync(await Http(client).PatchAsJsonAsync("/api/v1/users/me/payment-preference", new { preferredPaymentMode = "MobileMoney" }));

        // A remote service needs no address; the planned mode comes from the preference.
        var order = await OkAsync(await KeyedAsync(Http(client), $"/api/v1/offers/{offer}/orders", new { details = "Site pour mon salon de coiffure." }), HttpStatusCode.Created);
        Assert.Equal("MobileMoney", order.GetProperty("plannedPaymentMode").GetString());
        var prestation = await AcceptAsync(provider, order, price: 60000);
        await CompleteAsync(provider, client, prestation);

        await _api.RunTasksAsync();
        Assert.Equal("Terminee", Status(await OkAsync(await Http(client).GetAsync($"/api/v1/prestations/{prestation}"))));
        await LaterAsync(TimeSpan.FromHours(73)); // fenetreContestation
        await _api.RunTasksAsync();
        Assert.Equal("Validee", Status(await OkAsync(await Http(client).GetAsync($"/api/v1/prestations/{prestation}"))));
        Assert.True(await NotifiedAsync(provider, "PrestationConfirmee"));

        // While the balance is owed, the client sees where to send it; the mode at the confirmation is the effective one.
        Assert.Equal("+242061234541", (await PaymentAsync(client, prestation, "Solde")).GetProperty("payeeAccount").GetProperty("number").GetString());
        var confirmed = await SettleAsync(client, provider, prestation, "Solde", new { mode = "MobileMoney", @operator = "MTN" });
        Assert.Equal("MobileMoney", confirmed.GetProperty("mode").GetString());
    }

    [Fact]
    public async Task AT06_vente_with_articles_delivered_by_a_courier_and_confirmed_with_the_clients_code()
    {
        var seller = await ProviderAsync(Flea);
        var created = await OkAsync(await Http(seller).PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Flea), title = "Vaisselle de seconde main", description = "Assiettes en bon état.", type = "Bien",
            modality = "EnLocal", pricingMode = "Fixe", price = Money(5000), handoverModes = new[] { "LivraisonPlateforme", "RetraitClient" },
        }), HttpStatusCode.Created);
        var offer = Id(created);
        var item = Id(await OkAsync(await Http(seller).PostAsJsonAsync($"/api/v1/offers/{offer}/items", new { designation = "Assiette", price = Money(500) }), HttpStatusCode.Created));
        await OkAsync(await Http(seller).PostAsync($"/api/v1/offers/{offer}/publish", null));
        var courier = await _api.SignUpAsync(displayName: "Jules Livreur");
        await OkAsync(await Http(courier).PostAsJsonAsync("/api/v1/users/me/courier", new { locationId = await _api.CityAsync("Brazzaville"), coverageMode = "Ville" }),
            HttpStatusCode.Created);

        var client = await _api.SignUpAsync();
        var order = await OkAsync(await KeyedAsync(Http(client), $"/api/v1/offers/{offer}/orders", new
        {
            items = new[] { new { itemId = item, quantity = 4 } }, handoverMode = "LivraisonPlateforme",
            address = "12 rue Mbochi, Poto-Poto", locationId = await _api.CityAsync("Brazzaville"), plannedPaymentMode = "Especes",
        }), HttpStatusCode.Created);
        var prestation = Id(await OkAsync(await Http(seller).PostAsJsonAsync($"/api/v1/orders/{Id(order)}/accept", new { price = Money(2000), description = "Quatre assiettes." }),
            HttpStatusCode.Created));
        await OkAsync(await Http(client).PostAsync($"/api/v1/prestations/{prestation}/conditions/accept", null));
        await OkAsync(await Http(seller).PostAsync($"/api/v1/prestations/{prestation}/start", null));

        await OkAsync(await Http(seller).PostAsJsonAsync($"/api/v1/prestations/{prestation}/ready", new { pickupNote = "Marché Total, stand 4" }), HttpStatusCode.Created);
        var delivery = Id(Assert.Single((await OkAsync(await Http(courier).GetAsync("/api/v1/deliveries/available"))).GetProperty("items").EnumerateArray()));
        await OkAsync(await Http(courier).PostAsync($"/api/v1/deliveries/{delivery}/claim", null));
        await OkAsync(await Http(courier).PostAsync($"/api/v1/deliveries/{delivery}/pickup", null));
        await OkAsync(await Http(courier).PostAsync($"/api/v1/deliveries/{delivery}/deliver", null));
        var code = (await OkAsync(await Http(client).GetAsync($"/api/v1/prestations/{prestation}/delivery-code"))).GetProperty("code").GetString()!;
        Assert.Equal("Confirmee", Status(await OkAsync(await Http(courier).PostAsJsonAsync($"/api/v1/deliveries/{delivery}/confirm", new { code }))));

        // The client pays the courier's fee directly; only the courier confirms it.
        var fee = await SettleAsync(client, courier, prestation, "FraisLivraison");
        Assert.Equal(1500, fee.GetProperty("amount").GetProperty("amount").GetInt64());
        await OkAsync(await Http(seller).PostAsJsonAsync($"/api/v1/prestations/{prestation}/evidence", new { type = "Lien", url = "https://exemple.cg/remise" }), HttpStatusCode.Created);
        await OkAsync(await Http(seller).PostAsync($"/api/v1/prestations/{prestation}/complete", null));
        Assert.Equal("Validee", Status(await OkAsync(await Http(client).PostAsync($"/api/v1/prestations/{prestation}/validate", null))));
        Assert.Equal("Confirme", Status(await SettleAsync(client, seller, prestation, "Solde")));
    }

    [Fact]
    public async Task AT07_domicile_voie_B_a_request_reaches_only_the_concerned_providers_and_the_selected_proposal_becomes_a_prestation()
    {
        var cleaner = await ProviderAsync(Cleaning);
        var competitor = await ProviderAsync(Cleaning);
        var plumber = await ProviderAsync(Plumbing);
        var client = await _api.SignUpAsync(displayName: "Awa Cliente");

        var request = await OkAsync(await KeyedAsync(Http(client), "/api/v1/requests", new
        {
            categoryId = await _api.CategoryAsync(Cleaning), locationId = await _api.CityAsync("Brazzaville"),
            title = "Grand ménage avant une fête", description = "Appartement de trois pièces, samedi matin.", budget = Money(20000),
        }), HttpStatusCode.Created);
        Assert.Equal(2, request.GetProperty("recipientCount").GetInt32());
        var id = request.GetProperty("requestId").GetString()!;
        Assert.Single((await OkAsync(await Http(cleaner).GetAsync("/api/v1/requests/feed"))).GetProperty("items").EnumerateArray());
        Assert.Empty((await OkAsync(await Http(plumber).GetAsync("/api/v1/requests/feed"))).GetProperty("items").EnumerateArray());
        await ProblemAssert.IsAsync(await Http(plumber).GetAsync($"/api/v1/requests/{id}"), HttpStatusCode.Forbidden, "FORBIDDEN");

        var proposal = Id(await OkAsync(await KeyedAsync(Http(cleaner), $"/api/v1/requests/{id}/proposals",
            new { price = Money(18000), deposit = Money(5000), delay = "Samedi matin", conditions = "Produits fournis." }), HttpStatusCode.Created));
        await OkAsync(await KeyedAsync(Http(competitor), $"/api/v1/requests/{id}/proposals",
            new { price = Money(19000), delay = "Samedi", conditions = "Sans produits." }), HttpStatusCode.Created);
        // Private proposals: a provider does not see the other's.
        await ProblemAssert.IsAsync(await Http(competitor).GetAsync($"/api/v1/requests/{id}/proposals"), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(2, (await OkAsync(await Http(client).GetAsync($"/api/v1/requests/{id}/proposals"))).GetProperty("items").GetArrayLength());

        var prestation = await OkAsync(await KeyedAsync(Http(client), $"/api/v1/proposals/{proposal}/select", null), HttpStatusCode.Created);
        Assert.Equal("Planifiee", Status(prestation));
        Assert.Equal("Proposition", prestation.GetProperty("origin").GetString());
        Assert.Equal("Confirme", Status(await SettleAsync(client, cleaner, Id(prestation), "Acompte")));
        await CompleteAsync(cleaner, client, Id(prestation), termsAccepted: true);
        await OkAsync(await Http(client).PostAsync($"/api/v1/prestations/{Id(prestation)}/validate", null));
        var balance = await PaymentAsync(client, Id(prestation), "Solde");
        Assert.Equal(13000, balance.GetProperty("amount").GetProperty("amount").GetInt64());
    }

    // ---- AT-08 to AT-10: agreement deadlines, agenda, state machine, access control -------------------------

    [Fact]
    public async Task AT08_an_unanswered_order_expires_after_48_hours_and_refused_terms_revoke_the_prestation()
    {
        var provider = await ProviderAsync(Plumbing);
        var offer = await ServiceOfferAsync(provider, Plumbing, "Réparation de fuite d'eau");
        var client = await _api.SignUpAsync();

        var late = await OrderAsync(client, offer);
        var refused = await OrderAsync(client, offer);
        var prestation = await AcceptAsync(provider, refused);
        await ProblemAssert.HasFieldErrorAsync(await Http(client).PostAsJsonAsync($"/api/v1/prestations/{prestation}/conditions/refuse", new { reason = "" }), "reason", "REQUIRED");
        Assert.Equal("Revoquee", Status(await OkAsync(await Http(client).PostAsJsonAsync($"/api/v1/prestations/{prestation}/conditions/refuse", new { reason = "Prix trop élevé." }))));

        await LaterAsync(TimeSpan.FromHours(49)); // delaiReponseCommande = 48 h
        await ProblemAssert.IsAsync(await Http(provider).PostAsJsonAsync($"/api/v1/orders/{Id(late)}/accept", new { price = Money(15000), description = "Trop tard." }),
            HttpStatusCode.Conflict, "RESPONSE_WINDOW_EXPIRED");
        await _api.RunTasksAsync();
        Assert.Equal("Expiree", Status(await OkAsync(await Http(client).GetAsync($"/api/v1/orders/{Id(late)}"))));
    }

    [Fact]
    public async Task AT09_the_agenda_refuses_a_second_prestation_on_a_reserved_slot()
    {
        var provider = await ProviderAsync(Plumbing);
        var offer = await ServiceOfferAsync(provider, Plumbing, "Réparation de fuite d'eau");
        var tomorrow10 = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        await OkAsync(await Http(provider).PostAsJsonAsync("/api/v1/providers/me/slots", new { start = tomorrow10, end = tomorrow10.AddHours(2) }), HttpStatusCode.Created);
        await ProblemAssert.IsAsync(await Http(provider).PostAsJsonAsync("/api/v1/providers/me/slots", new { start = tomorrow10.AddHours(1), end = tomorrow10.AddHours(3) }),
            HttpStatusCode.Conflict, "SLOT_OVERLAP");
        var first = await _api.SignUpAsync();
        var second = await _api.SignUpAsync();

        var a = await AcceptAsync(provider, await OrderAsync(first, offer, desiredStart: tomorrow10), start: tomorrow10.AddMinutes(30));
        var orderB = await OrderAsync(second, offer, desiredStart: tomorrow10);
        var b = await AcceptAsync(provider, orderB, start: tomorrow10.AddMinutes(45)); // not reserved yet: both may be proposed
        Assert.Equal("Planifiee", Status(await OkAsync(await Http(first).PostAsync($"/api/v1/prestations/{a}/conditions/accept", null))));

        // The second validation on the same slot is refused, and a new acceptance on it as well.
        await ProblemAssert.IsAsync(await Http(second).PostAsync($"/api/v1/prestations/{b}/conditions/accept", null), HttpStatusCode.Conflict, "SLOT_TAKEN");
        var orderC = await OrderAsync(second, offer, desiredStart: tomorrow10);
        await ProblemAssert.IsAsync(await Http(provider).PostAsJsonAsync($"/api/v1/orders/{Id(orderC)}/accept",
            new { price = Money(15000), startDate = tomorrow10.AddHours(1), description = "Même créneau." }), HttpStatusCode.Conflict, "SLOT_TAKEN");
        await using var db = _api.NewContext();
        Assert.Equal(1, await db.Prestations.CountAsync(p => p.ProviderId == provider.UserId && p.Status == ServNova.Modules.Transactions.Domain.PrestationStatus.Planifiee));
    }

    [Fact]
    public async Task AT10_invalid_transitions_and_unauthorised_accesses_are_refused()
    {
        var provider = await ProviderAsync(Plumbing);
        var offer = await ServiceOfferAsync(provider, Plumbing, "Réparation de fuite d'eau");
        var client = await _api.SignUpAsync();
        var stranger = await _api.SignUpAsync();
        _ = Http(stranger); // signed in again with the others when the clock moves
        var order = await OrderAsync(client, offer);
        var prestation = await AcceptAsync(provider, order);

        // State machine: no step skipped, each action by its actor only.
        await ProblemAssert.IsAsync(await Http(provider).PostAsync($"/api/v1/prestations/{prestation}/start", null), HttpStatusCode.Conflict, "INVALID_TRANSITION");
        await ProblemAssert.IsAsync(await Http(provider).PostAsync($"/api/v1/prestations/{prestation}/conditions/accept", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        await OkAsync(await Http(client).PostAsync($"/api/v1/prestations/{prestation}/conditions/accept", null));
        await ProblemAssert.IsAsync(await Http(provider).PostAsync($"/api/v1/prestations/{prestation}/complete", null), HttpStatusCode.Conflict, "INVALID_TRANSITION");
        await ProblemAssert.IsAsync(await Http(client).PostAsync($"/api/v1/prestations/{prestation}/validate", null), HttpStatusCode.Conflict, "INVALID_TRANSITION");
        await LaterAsync(TimeSpan.FromHours(2));
        await ProblemAssert.IsAsync(await Http(client).PostAsync($"/api/v1/prestations/{prestation}/start", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.IsAsync(await Http(provider).PostAsJsonAsync($"/api/v1/orders/{Id(order)}/accept", new { price = Money(15000), description = "Encore." }),
            HttpStatusCode.Conflict, "INVALID_TRANSITION");

        // Another user's resources: not found, as if they did not exist.
        await ProblemAssert.IsAsync(await Http(stranger).GetAsync($"/api/v1/orders/{Id(order)}"), HttpStatusCode.NotFound, "NOT_FOUND");
        await ProblemAssert.IsAsync(await Http(stranger).GetAsync($"/api/v1/prestations/{prestation}"), HttpStatusCode.NotFound, "NOT_FOUND");
        await ProblemAssert.IsAsync(await Http(stranger).GetAsync($"/api/v1/prestations/{prestation}/history"), HttpStatusCode.NotFound, "NOT_FOUND");
        await ProblemAssert.IsAsync(await Http(stranger).GetAsync($"/api/v1/prestations/{prestation}/payments"), HttpStatusCode.NotFound, "NOT_FOUND");
        await ProblemAssert.IsAsync(await Http(stranger).PostAsJsonAsync($"/api/v1/prestations/{prestation}/revoke", new { reason = "x" }), HttpStatusCode.NotFound, "NOT_FOUND");

        // Without a session, and without the permission of the administration.
        var anonymous = _api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/prestations")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/users/me")).StatusCode);
        string[] admin = ["users", "verifications", "disputes", "prestations", "journal", "commissions", "parameters", "offers"];
        foreach (var route in admin)
            await ProblemAssert.IsAsync(await Http(provider).GetAsync($"/api/v1/admin/{route}"), HttpStatusCode.Forbidden, "FORBIDDEN");
        var journalOnly = await AdminAsync("journal.read");
        await OkAsync(await Http(journalOnly).GetAsync("/api/v1/admin/journal"));
        await ProblemAssert.IsAsync(await Http(journalOnly).GetAsync("/api/v1/admin/users"), HttpStatusCode.Forbidden, "FORBIDDEN");

        // The history keeps every step and cannot be changed (append-only table).
        Assert.Equal(["EnAttente", "Acceptee", "EnAttenteDeValidation", "Planifiee"], await HistoryAsync(client, prestation));
    }

    // ---- AT-11 to AT-13: payment, commission, closing --------------------------------------------------------

    [Fact]
    public async Task AT11_a_payment_is_confirmed_only_by_its_beneficiary_and_not_received_reopens_it()
    {
        var provider = await ProviderAsync(Plumbing, mobileMoney: "+242061234541");
        var offer = await ServiceOfferAsync(provider, Plumbing, "Réparation de fuite d'eau");
        var client = await _api.SignUpAsync();
        var prestation = await AcceptAsync(provider, await OrderAsync(client, offer), deposit: 5000);
        await OkAsync(await Http(client).PostAsync($"/api/v1/prestations/{prestation}/conditions/accept", null));
        var deposit = Id(await PaymentAsync(client, prestation, "Acompte"));

        await ProblemAssert.IsAsync(await KeyedAsync(Http(provider), $"/api/v1/payments/{deposit}/declare", new { mode = "Especes" }), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.IsAsync(await Http(provider).PostAsync($"/api/v1/payments/{deposit}/confirm", null), HttpStatusCode.Conflict, "PAYMENT_NOT_ALLOWED_STATE");
        await OkAsync(await KeyedAsync(Http(client), $"/api/v1/payments/{deposit}/declare", new { mode = "MobileMoney", @operator = "MTN" }));
        await ProblemAssert.IsAsync(await Http(client).PostAsync($"/api/v1/payments/{deposit}/confirm", null), HttpStatusCode.Forbidden, "NOT_BENEFICIARY");
        Assert.Equal("Conteste", Status(await OkAsync(await Http(provider).PostAsync($"/api/v1/payments/{deposit}/not-received", null))));
        Assert.True(await NotifiedAsync(client, "PaiementNonRecu"));

        // The start waits for the deposit (D53: the platform holds no money, it only follows the declarations).
        await LaterAsync(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.Conflict, (await Http(provider).PostAsync($"/api/v1/prestations/{prestation}/start", null)).StatusCode);
        await OkAsync(await KeyedAsync(Http(client), $"/api/v1/payments/{deposit}/declare", new { mode = "Especes" }));
        Assert.Equal("Confirme", Status(await OkAsync(await Http(provider).PostAsync($"/api/v1/payments/{deposit}/confirm", null))));
        Assert.Equal("EnCours", Status(await OkAsync(await Http(provider).PostAsync($"/api/v1/prestations/{prestation}/start", null))));
        var payments = await OkAsync(await Http(client).GetAsync($"/api/v1/prestations/{prestation}/payments"));
        Assert.All(payments.EnumerateArray(), p => Assert.Equal("Confirme", Status(p))); // only the deposit exists, confirmed by its beneficiary
    }

    [Fact]
    public async Task AT12_two_operations_are_exempted_then_the_commission_needs_a_mandate_and_is_collected_once()
    {
        var provider = await ProviderAsync(Plumbing, mobileMoney: "+242061234541");
        var offer = await ServiceOfferAsync(provider, Plumbing, "Réparation de fuite d'eau");
        var client = await _api.SignUpAsync();

        // Prestation 1: deposit and balance (two operations, exempted).
        var first = await AcceptAsync(provider, await OrderAsync(client, offer), deposit: 5000);
        await OkAsync(await Http(client).PostAsync($"/api/v1/prestations/{first}/conditions/accept", null));
        Assert.Equal("Exoneree", (await SettleAsync(client, provider, first, "Acompte")).GetProperty("commission").GetProperty("status").GetString());
        await CompleteAsync(provider, client, first, termsAccepted: true);
        await OkAsync(await Http(client).PostAsync($"/api/v1/prestations/{first}/validate", null));
        Assert.Equal("Exoneree", (await SettleAsync(client, provider, first, "Solde")).GetProperty("commission").GetProperty("status").GetString());

        // Prestation 2: the third operation is due; without mandate, a new acceptance is refused.
        var second = await AcceptAsync(provider, await OrderAsync(client, offer), deposit: 5000);
        await OkAsync(await Http(client).PostAsync($"/api/v1/prestations/{second}/conditions/accept", null));
        var third = (await SettleAsync(client, provider, second, "Acompte")).GetProperty("commission");
        Assert.Equal("Due", third.GetProperty("status").GetString());
        Assert.Equal(250, third.GetProperty("amount").GetProperty("amount").GetInt64());
        var blocked = await OrderAsync(client, offer);
        await ProblemAssert.IsAsync(await Http(provider).PostAsJsonAsync($"/api/v1/orders/{Id(blocked)}/accept",
            new { price = Money(15000), startDate = _api.Clock.GetUtcNow().AddHours(3), description = "x" }), HttpStatusCode.Conflict, "COMMISSION_UNPAID");

        // A refused mandate (simulated operator: number ending with 99) keeps the block.
        await OkAsync(await KeyedAsync(Http(provider), "/api/v1/me/mandate", new { @operator = "MTN", phone = "+242061234599" }), HttpStatusCode.Accepted);
        await _api.RunTasksAsync();
        Assert.Equal("Refuse", Status(await OkAsync(await Http(provider).GetAsync("/api/v1/me/mandate"))));
        Assert.True((await OkAsync(await Http(provider).GetAsync("/api/v1/me/commissions"))).GetProperty("blocked").GetBoolean());

        // An approved mandate: the commission is collected once, even if the tasks run again.
        await OkAsync(await KeyedAsync(Http(provider), "/api/v1/me/mandate", new { @operator = "MTN", phone = "+242061234567" }), HttpStatusCode.Accepted);
        for (var i = 0; i < 4; i++)
            await _api.RunTasksAsync();
        var overview = await OkAsync(await Http(provider).GetAsync("/api/v1/me/commissions"));
        Assert.False(overview.GetProperty("blocked").GetBoolean());
        Assert.Equal("Reussi", overview.GetProperty("items").EnumerateArray().Single(c => Status(c) == "Reglee").GetProperty("lastCollection").GetProperty("status").GetString());
        await using (var db = _api.NewContext())
            Assert.Equal(1, await db.Collections.CountAsync(c => c.Status == ServNova.Modules.Payments.Domain.CollectionStatus.Reussi));
        await OkAsync(await Http(provider).PostAsJsonAsync($"/api/v1/orders/{Id(blocked)}/accept",
            new { price = Money(15000), startDate = _api.Clock.GetUtcNow().AddHours(3), description = "Remplacement du joint." }), HttpStatusCode.Created);
    }

    [Fact]
    public async Task AT13_early_or_double_reviews_are_refused_and_a_dispute_is_decided_by_the_administrator()
    {
        var provider = await ProviderAsync(Plumbing);
        var offer = await ServiceOfferAsync(provider, Plumbing, "Réparation de fuite d'eau");
        var client = await _api.SignUpAsync(displayName: "Awa Cliente");
        var prestation = await AcceptAsync(provider, await OrderAsync(client, offer));
        await CompleteAsync(provider, client, prestation);
        await ProblemAssert.IsAsync(await Http(client).PostAsJsonAsync($"/api/v1/prestations/{prestation}/reviews", new { rating = 5 }), HttpStatusCode.Conflict, "PRESTATION_NOT_VALIDATED");

        // The client contests with a photo; the automatic validation stops.
        var file = new ByteArrayContent(Png);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var form = new MultipartFormDataContent { { new StringContent("PieceLitige"), "purpose" }, { file, "file", "fuite.png" } };
        var piece = (await OkAsync(await Http(client).PostAsync("/api/v1/files", form), HttpStatusCode.Created)).GetProperty("fileId").GetString();
        var dispute = Id(await OkAsync(await KeyedAsync(Http(client), $"/api/v1/prestations/{prestation}/disputes",
            new { reason = "NonConforme", description = "La fuite est revenue.", evidenceFileIds = new[] { piece } }), HttpStatusCode.Created));
        await LaterAsync(TimeSpan.FromHours(80));
        await _api.RunTasksAsync();
        Assert.Equal("Contestee", Status(await OkAsync(await Http(client).GetAsync($"/api/v1/prestations/{prestation}"))));

        // The administrator takes it, reads the piece, decides; the decision is in the journal.
        var admin = await AdminAsync("disputes.resolve", "journal.read");
        var taken = await OkAsync(await Http(admin).PostAsync($"/api/v1/admin/disputes/{dispute}/take", null));
        Assert.Equal(HttpStatusCode.OK, (await Http(admin).GetAsync(taken.GetProperty("evidence")[0].GetProperty("fileUrl").GetString())).StatusCode);
        await OkAsync(await Http(admin).PostAsJsonAsync($"/api/v1/admin/disputes/{dispute}/decide", new { decision = "Avertissement", reason = "Le prestataire reprend la réparation." }));
        Assert.Equal("Validee", Status(await OkAsync(await Http(client).GetAsync($"/api/v1/prestations/{prestation}"))));
        Assert.True(await NotifiedAsync(provider, "LitigeDecide"));
        var journal = await OkAsync(await Http(admin).GetAsync("/api/v1/admin/journal?action=disputes."));
        Assert.Contains(journal.GetProperty("items").EnumerateArray(), l => l.GetProperty("action").GetString() == "disputes.decide");

        // Once validated: one review per party, never two.
        await OkAsync(await Http(client).PostAsJsonAsync($"/api/v1/prestations/{prestation}/reviews", new { rating = 3, comment = "Réglé après litige." }), HttpStatusCode.Created);
        await ProblemAssert.IsAsync(await Http(client).PostAsJsonAsync($"/api/v1/prestations/{prestation}/reviews", new { rating = 5 }), HttpStatusCode.Conflict, "REVIEW_ALREADY_SUBMITTED");
        Assert.Equal(["EnAttente", "Acceptee", "EnAttenteDeValidation", "Planifiee", "EnCours", "Terminee", "Contestee", "Validee"], await HistoryAsync(client, prestation));
    }
}
