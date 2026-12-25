using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ServNova.Integration.Tests.Api;

/// <summary>Quarters in the search, the requests and the map, and Cameroon as the second country (D92).</summary>
public sealed class QuarterTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Plumbing = "Travaux/Plomberie";
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private async Task<List<JsonElement>> LocationsAsync(string query) =>
        (await (await _api.CreateClient().GetAsync("/api/v1/locations?" + query)).ReadAsync<List<JsonElement>>())!;

    /// <summary>A plumber with one published offer; returns the session.</summary>
    private async Task<Session> PlumberAsync(Guid location, string coverage, string country = "CG", string modality = "ADomicile")
    {
        var session = await _api.SignUpAsync(countryCode: country);
        var client = _api.Authorized(session);
        var category = await _api.CategoryAsync(Plumbing);
        (await client.PostAsJsonAsync("/api/v1/users/me/provider", new { businessName = "Plombier", workLocationId = location, coverageMode = coverage, serviceIds = new[] { category } }))
            .EnsureSuccessStatusCode();
        var created = await client.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = category, title = "Fuite", description = "Réparation de fuite", type = "Service", modality,
            pricingMode = "Fixe", price = new { amount = 5000, currency = "XAF" },
        });
        created.EnsureSuccessStatusCode();
        var id = (await created.ReadAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PostAsync($"/api/v1/offers/{id}/publish", null)).EnsureSuccessStatusCode();
        return session;
    }

    private async Task<List<JsonElement>> SearchAsync(string query)
    {
        var response = await _api.CreateClient().GetAsync("/api/v1/offers?" + query);
        response.EnsureSuccessStatusCode();
        return [.. (await response.ReadAsync<JsonElement>()).GetProperty("items").EnumerateArray()];
    }

    private static List<Guid> Providers(IEnumerable<JsonElement> items) => items.Select(i => i.GetProperty("provider").GetProperty("id").GetGuid()).ToList();

    [Fact]
    public async Task A_city_opens_on_its_quarters()
    {
        var douala = Assert.Single(await LocationsAsync("countryCode=CM&q=douala"));
        Assert.True(douala.GetProperty("districtCount").GetInt32() > 50);
        Assert.InRange(douala.GetProperty("point").GetProperty("lat").GetDouble(), 3.9, 4.2);

        var quarters = await LocationsAsync($"countryCode=CM&cityId={douala.GetProperty("id").GetGuid()}&limit=100");
        Assert.Equal(douala.GetProperty("districtCount").GetInt32(), quarters.Count);
        Assert.All(quarters, q => Assert.Equal("Douala", q.GetProperty("city").GetString()));
        Assert.Equal("Akwa", quarters[0].GetProperty("district").GetString());

        var filtered = await LocationsAsync($"cityId={douala.GetProperty("id").GetGuid()}&q=deido");
        Assert.Equal(["Deido", "New Deido"], filtered.Select(q => q.GetProperty("district").GetString()));
        await ProblemAssert.HasFieldErrorAsync(await _api.CreateClient().GetAsync($"/api/v1/locations?cityId={Guid.CreateVersion7()}"), "cityId", "INVALID");
    }

    [Fact]
    public async Task A_quarter_reaches_its_neighbours_and_not_the_other_end_of_the_city()
    {
        var bacongo = await _api.QuarterAsync("Brazzaville", "Bacongo");
        var plumber = await PlumberAsync(bacongo, "Quartier");

        Assert.Contains(plumber.UserId, Providers(await SearchAsync($"locationId={bacongo}")));
        Assert.Contains(plumber.UserId, Providers(await SearchAsync($"locationId={await _api.QuarterAsync("Brazzaville", "Moukoundzi-Ngouaka")}")));
        Assert.Empty(await SearchAsync($"locationId={await _api.QuarterAsync("Brazzaville", "Djiri")}"));
        // « Brazzaville » alone may be any quarter; Dolisie has its own Bacongo.
        Assert.Contains(plumber.UserId, Providers(await SearchAsync($"locationId={await _api.CityAsync("Brazzaville")}")));
        Assert.Empty(await SearchAsync($"locationId={await _api.QuarterAsync("Dolisie", "Bacongo")}"));
    }

    [Fact]
    public async Task The_nearest_quarter_comes_first()
    {
        var far = await PlumberAsync(await _api.QuarterAsync("Brazzaville", "Djiri"), "Ville");
        var near = await PlumberAsync(await _api.QuarterAsync("Brazzaville", "Poto-Poto"), "Ville");

        var hits = await SearchAsync($"locationId={await _api.QuarterAsync("Brazzaville", "Poto-Poto")}");

        Assert.Equal([near.UserId, far.UserId], Providers(hits));
        Assert.Equal(0, hits[0].GetProperty("distanceKm").GetDouble());
        Assert.True(hits[1].GetProperty("distanceKm").GetDouble() > 5);
    }

    [Fact]
    public async Task The_quarter_coverage_needs_a_quarter()
    {
        var client = _api.Authorized(await _api.SignUpAsync());
        var city = await _api.CityAsync("Brazzaville");
        var refused = await client.PostAsJsonAsync("/api/v1/users/me/provider",
            new { businessName = "Sans quartier", workLocationId = city, coverageMode = "Quartier", serviceIds = new[] { await _api.CategoryAsync(Plumbing) } });
        await ProblemAssert.IsAsync(refused, HttpStatusCode.UnprocessableEntity, "DISTRICT_REQUIRED");
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/users/me/courier", new { locationId = city, coverageMode = "Quartier" }),
            HttpStatusCode.UnprocessableEntity, "DISTRICT_REQUIRED");

        var provider = _api.Authorized(await _api.ProviderAsync());
        await ProblemAssert.IsAsync(await provider.PatchAsJsonAsync("/api/v1/providers/me", new { coverageMode = "Quartier" }), HttpStatusCode.UnprocessableEntity, "DISTRICT_REQUIRED");
        var both = await provider.PatchAsJsonAsync("/api/v1/providers/me", new { coverageMode = "Quartier", workLocationId = await _api.QuarterAsync("Brazzaville", "Ouenzé") });
        Assert.Equal(HttpStatusCode.OK, both.StatusCode);
    }

    [Fact]
    public async Task Working_from_home_never_gives_the_quarter_away()
    {
        var djiri = await _api.QuarterAsync("Brazzaville", "Djiri");
        var plumber = await PlumberAsync(await _api.CityAsync("Brazzaville"), "Ville");
        (await _api.Authorized(plumber).PatchAsJsonAsync("/api/v1/providers/me", new { homeLocationId = djiri, activeLocation = "Domicile" })).EnsureSuccessStatusCode();

        var hit = Assert.Single(await SearchAsync($"locationId={djiri}"));
        Assert.True(hit.GetProperty("distanceKm").GetDouble() > 5); // from the centre of the city
        Assert.Equal(JsonValueKind.Null, hit.GetProperty("provider").GetProperty("quartier").ValueKind);

        var pin = Assert.Single((await (await _api.CreateClient().GetAsync("/api/v1/offers/map?bbox=15.0,-4.5,15.5,-4.0")).ReadAsync<JsonElement>()).EnumerateArray());
        await using var db = _api.NewContext();
        var city = await db.Locations.SingleAsync(l => l.City == "Brazzaville" && l.District == null);
        Assert.Equal((double)city.Latitude, pin.GetProperty("quartierPoint").GetProperty("lat").GetDouble(), 4);
    }

    [Fact]
    public async Task Each_country_keeps_its_offers_and_its_requests()
    {
        var congo = await PlumberAsync(await _api.QuarterAsync("Brazzaville", "Ouenzé"), "Ville", modality: "ADistance");
        var akwa = await _api.QuarterAsync("Douala", "Akwa");
        var cameroon = await PlumberAsync(akwa, "Ville", "CM", "ADistance");

        Assert.Equal([congo.UserId], Providers(await SearchAsync("countryCode=cg")));
        Assert.Equal([cameroon.UserId], Providers(await SearchAsync("countryCode=CM")));
        Assert.Equal([cameroon.UserId], Providers(await SearchAsync($"locationId={akwa}"))); // remote offers too (D58)

        // A request without a place reaches the providers of its client's country.
        var client = _api.Authorized(await _api.SignUpAsync(countryCode: "CM"));
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/requests")
        {
            Content = JsonContent.Create(new { categoryId = await _api.CategoryAsync(Plumbing), title = "Conseil", description = "À distance", currency = "XAF" }),
        };
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var created = await client.SendAsync(message);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(1, (await created.ReadAsync<JsonElement>()).GetProperty("recipientCount").GetInt32());

        async Task<int> FeedAsync(Session s) =>
            (await (await _api.Authorized(s).GetAsync("/api/v1/requests/feed")).ReadAsync<JsonElement>()).GetProperty("items").GetArrayLength();
        Assert.Equal(1, await FeedAsync(cameroon));
        Assert.Equal(0, await FeedAsync(congo));
    }

    [Fact]
    public async Task An_order_does_not_cross_a_border()
    {
        await PlumberAsync(await _api.QuarterAsync("Brazzaville", "Ouenzé"), "Ville");
        var offer = Assert.Single(await SearchAsync("countryCode=CG")).GetProperty("offer").GetProperty("id").GetGuid();
        var client = _api.Authorized(await _api.SignUpAsync(countryCode: "CM"));
        using var message = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/offers/{offer}/orders")
        {
            Content = JsonContent.Create(new { address = "Rue de la Joie", locationId = await _api.QuarterAsync("Douala", "Akwa"), plannedPaymentMode = "Especes" }),
        };
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ProblemAssert.HasFieldErrorAsync(await client.SendAsync(message), "locationId", "NOT_ALLOWED");
    }

    [Fact]
    public async Task The_operator_follows_the_country_of_the_number()
    {
        var provider = _api.Authorized(await PlumberAsync(await _api.QuarterAsync("Yaoundé", "Bastos"), "Ville", "CM"));

        var orange = await provider.PatchAsJsonAsync("/api/v1/providers/me", new { mobileMoneyOperator = "Orange", mobileMoneyNumber = "+237690000041" });
        Assert.Equal("Orange", (await orange.ReadAsync<JsonElement>()).GetProperty("mobileMoneyOperator").GetString());
        await ProblemAssert.HasFieldErrorAsync(await provider.PatchAsJsonAsync("/api/v1/providers/me", new { mobileMoneyOperator = "Airtel" }), "mobileMoneyOperator", "NOT_ALLOWED");
        await ProblemAssert.HasFieldErrorAsync(await provider.PatchAsJsonAsync("/api/v1/providers/me", new { mobileMoneyNumber = "+33612345678" }), "mobileMoneyNumber", "INVALID");

        using var mandate = new HttpRequestMessage(HttpMethod.Post, "/api/v1/me/mandate") { Content = JsonContent.Create(new { @operator = "Airtel", phone = "+237690000041" }) };
        mandate.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ProblemAssert.HasFieldErrorAsync(await provider.SendAsync(mandate), "operator", "NOT_ALLOWED");
    }
}
