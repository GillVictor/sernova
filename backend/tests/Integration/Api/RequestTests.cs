using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ServNova.Integration.Tests.Api;

/// <summary>
/// Lot 6, voie B (D77): requests (EP-038 to EP-043), private proposals (EP-044 to EP-049) and the selection that
/// opens a scheduled prestation (EP-050); expiry and reopening after a revocation (state machine, section 2).
/// </summary>
public sealed class RequestTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Plumbing = "Travaux/Plomberie";
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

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

    private async Task<string> PublishAsync(HttpClient client, string title = "Fuite sous l'évier", bool withPlace = true)
    {
        var created = await OkAsync(await KeyedAsync(client, "/api/v1/requests", new
        {
            categoryId = await _api.CategoryAsync(Plumbing),
            locationId = withPlace ? await _api.CityAsync("Brazzaville") : (Guid?)null,
            title,
            description = "L'eau coule sous l'évier de la cuisine depuis hier.",
            budget = new { amount = 20000, currency = "XAF" },
        }), HttpStatusCode.Created);
        return created.GetProperty("requestId").GetString()!;
    }

    private static Task<HttpResponseMessage> ProposeAsync(HttpClient provider, string request, long price, long? deposit = null) =>
        KeyedAsync(provider, $"/api/v1/requests/{request}/proposals", new
        {
            price = new { amount = price, currency = "XAF" },
            deposit = deposit is { } d ? new { amount = d, currency = "XAF" } : null,
            delay = "Demain matin",
            conditions = "Remplacement du siphon et du joint.",
        });

    [Fact]
    public async Task A_request_reaches_the_providers_of_the_service_who_cover_its_place_and_the_client_selects_one_proposal()
    {
        var first = _api.Authorized(await _api.ProviderAsync(Plumbing));
        var second = _api.Authorized(await _api.ProviderAsync(Plumbing));
        var otherService = _api.Authorized(await _api.ProviderAsync());
        var clientSession = await _api.SignUpAsync(displayName: "Awa Cliente");
        var client = _api.Authorized(clientSession);

        var created = await OkAsync(await KeyedAsync(client, "/api/v1/requests", new
        {
            categoryId = await _api.CategoryAsync(Plumbing), locationId = await _api.CityAsync("Brazzaville"), place = "EnPresentiel",
            title = "Fuite sous l'évier", description = "L'eau coule.", currency = "XAF",
        }), HttpStatusCode.Created);
        Assert.Equal(2, created.GetProperty("recipientCount").GetInt32());
        var id = created.GetProperty("requestId").GetString()!;

        // The feed: the providers of the service see it, without the client's identity; the others do not.
        var feed = await OkAsync(await first.GetAsync("/api/v1/requests/feed"));
        var item = Assert.Single(feed.GetProperty("items").EnumerateArray());
        Assert.Equal("Fuite sous l'évier", item.GetProperty("request").GetProperty("title").GetString());
        Assert.Equal("EnPresentiel", item.GetProperty("request").GetProperty("place").GetString()); // indicative (D87)
        Assert.DoesNotContain("Awa", item.GetRawText(), StringComparison.Ordinal);
        Assert.Empty((await OkAsync(await otherService.GetAsync("/api/v1/requests/feed"))).GetProperty("items").EnumerateArray());
        await ProblemAssert.IsAsync(await otherService.GetAsync($"/api/v1/requests/{id}"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.IsAsync(await ProposeAsync(otherService, id, 10000), HttpStatusCode.Forbidden, "NOT_ELIGIBLE");
        await ProblemAssert.IsAsync(await ProposeAsync(client, id, 10000), HttpStatusCode.Forbidden, "OWN_REQUEST");
        Assert.Contains((await OkAsync(await first.GetAsync("/api/v1/notifications"))).GetProperty("items").EnumerateArray(), n => n.GetProperty("type").GetString() == "NouvelleDemande");

        // Two proposals; one per provider.
        var p1 = await OkAsync(await ProposeAsync(first, id, 18000, deposit: 5000), HttpStatusCode.Created);
        await ProblemAssert.IsAsync(await ProposeAsync(first, id, 17000), HttpStatusCode.Conflict, "ALREADY_PROPOSED");
        var p2 = await OkAsync(await ProposeAsync(second, id, 15000), HttpStatusCode.Created);
        await ProblemAssert.HasFieldErrorAsync(await first.PatchAsJsonAsync($"/api/v1/proposals/{p1.GetProperty("id")}", new { deposit = new { amount = 20000 } }), "deposit", "OUT_OF_RANGE");
        var updated = await OkAsync(await first.PatchAsJsonAsync($"/api/v1/proposals/{p1.GetProperty("id")}", new { price = new { amount = 16000 } }));
        Assert.Equal(16000, updated.GetProperty("price").GetProperty("amount").GetInt64());
        Assert.Equal(5000, updated.GetProperty("deposit").GetProperty("amount").GetInt64());

        // The client compares, cheapest first, with the providers' public cards only.
        var received = await OkAsync(await client.GetAsync($"/api/v1/requests/{id}/proposals"));
        var lines = received.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([15000L, 16000L], lines.Select(l => l.GetProperty("proposal").GetProperty("price").GetProperty("amount").GetInt64()));
        Assert.Equal("Atelier Test", lines[0].GetProperty("provider").GetProperty("businessName").GetString());
        await ProblemAssert.IsAsync(await first.GetAsync($"/api/v1/requests/{id}/proposals"), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(2, (await OkAsync(await client.GetAsync($"/api/v1/requests/{id}"))).GetProperty("proposalCount").GetInt32());

        // Selecting the first: a scheduled prestation with its terms and its expected deposit; the other is set aside.
        var prestation = await OkAsync(await KeyedAsync(client, $"/api/v1/proposals/{p1.GetProperty("id")}/select", null), HttpStatusCode.Created);
        Assert.Equal("Planifiee", prestation.GetProperty("status").GetString());
        Assert.Equal("Proposition", prestation.GetProperty("origin").GetString());
        Assert.Equal(16000, prestation.GetProperty("terms").GetProperty("price").GetProperty("amount").GetInt64());
        var payments = await OkAsync(await client.GetAsync($"/api/v1/prestations/{prestation.GetProperty("id")}/payments"));
        Assert.Equal("Acompte", Assert.Single(payments.EnumerateArray()).GetProperty("nature").GetString());
        Assert.Equal("Attribuee", (await OkAsync(await client.GetAsync($"/api/v1/requests/{id}"))).GetProperty("status").GetString());
        var mine = await OkAsync(await second.GetAsync("/api/v1/proposals/mine"));
        Assert.Equal("NonRetenue", Assert.Single(mine.GetProperty("items").EnumerateArray()).GetProperty("status").GetString());
        Assert.Contains((await OkAsync(await first.GetAsync("/api/v1/notifications"))).GetProperty("items").EnumerateArray(), n => n.GetProperty("type").GetString() == "PropositionRetenue");
        await ProblemAssert.IsAsync(await KeyedAsync(client, $"/api/v1/proposals/{p2.GetProperty("id")}/select", null), HttpStatusCode.Conflict, "PROPOSAL_NOT_ACTIVE");
        Assert.Empty((await OkAsync(await second.GetAsync("/api/v1/requests/feed"))).GetProperty("items").EnumerateArray());

        // Revoked before its start: the request reopens and the set-aside proposal is active again.
        await OkAsync(await client.PostAsJsonAsync($"/api/v1/prestations/{prestation.GetProperty("id")}/revoke", new { reason = "Empêchement" }));
        var reopened = await OkAsync(await client.GetAsync($"/api/v1/requests/{id}"));
        Assert.Equal("Ouverte", reopened.GetProperty("status").GetString());
        var again = await OkAsync(await second.GetAsync("/api/v1/proposals/mine"));
        Assert.Equal("Active", Assert.Single(again.GetProperty("items").EnumerateArray()).GetProperty("status").GetString());
        var firstAgain = await OkAsync(await first.GetAsync("/api/v1/proposals/mine"));
        Assert.Equal("NonRetenue", Assert.Single(firstAgain.GetProperty("items").EnumerateArray()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task The_cap_withdrawal_rejection_and_closing_follow_the_rules()
    {
        var admin = await _api.SignUpAsync();
        await _api.GrantAsync(admin, "settings.manage");
        await OkAsync(await _api.Authorized(admin).PatchAsJsonAsync("/api/v1/admin/parameters/maxPropositionsParDemande", new { value = "1" }));

        var first = _api.Authorized(await _api.ProviderAsync(Plumbing));
        var second = _api.Authorized(await _api.ProviderAsync(Plumbing));
        var client = _api.Authorized(await _api.SignUpAsync());
        var id = await PublishAsync(client);

        var p1 = await OkAsync(await ProposeAsync(first, id, 18000), HttpStatusCode.Created);
        await ProblemAssert.IsAsync(await ProposeAsync(second, id, 15000), HttpStatusCode.Conflict, "PROPOSAL_CAP_REACHED");
        // Withdrawn, the place is free again; a provider answers a request once even after withdrawing.
        await OkAsync(await first.PostAsync($"/api/v1/proposals/{p1.GetProperty("id")}/withdraw", null));
        await ProblemAssert.IsAsync(await ProposeAsync(first, id, 17000), HttpStatusCode.Conflict, "ALREADY_PROPOSED");
        var p2 = await OkAsync(await ProposeAsync(second, id, 15000), HttpStatusCode.Created);
        var rejected = await OkAsync(await client.PostAsJsonAsync($"/api/v1/proposals/{p2.GetProperty("id")}/reject", new { reason = "Trop tard" }));
        Assert.Equal("NonRetenue", rejected.GetProperty("status").GetString());
        await ProblemAssert.IsAsync(await second.PostAsync($"/api/v1/proposals/{p2.GetProperty("id")}/withdraw", null), HttpStatusCode.Conflict, "PROPOSAL_NOT_ACTIVE");
        await ProblemAssert.IsAsync(await first.PostAsJsonAsync($"/api/v1/proposals/{p2.GetProperty("id")}/reject", new { }), HttpStatusCode.NotFound, "NOT_FOUND");

        var closed = await OkAsync(await client.PostAsync($"/api/v1/requests/{id}/close", null));
        Assert.Equal("Fermee", closed.GetProperty("status").GetString());
        await ProblemAssert.IsAsync(await client.PostAsync($"/api/v1/requests/{id}/close", null), HttpStatusCode.Conflict, "REQUEST_NOT_OPEN");
        var mine = await OkAsync(await client.GetAsync("/api/v1/requests/mine"));
        Assert.Equal("Fermee", Assert.Single(mine.GetProperty("items").EnumerateArray()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task An_open_request_expires_extends_and_a_client_keeps_a_limited_number_open()
    {
        var providerSession = await _api.ProviderAsync(Plumbing);
        var provider = _api.Authorized(providerSession);
        var clientSession = await _api.SignUpAsync();
        var client = _api.Authorized(clientSession);
        var id = await PublishAsync(client);
        var proposal = await OkAsync(await ProposeAsync(provider, id, 18000), HttpStatusCode.Created);

        var extended = await OkAsync(await client.PostAsJsonAsync($"/api/v1/requests/{id}/extend", new { hours = 24 }));
        Assert.Equal(_api.Clock.GetUtcNow().AddHours(96), extended.GetProperty("expiresAt").GetDateTimeOffset());
        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync($"/api/v1/requests/{id}/extend", new { hours = 0 }), "hours", "OUT_OF_RANGE");

        // A remote request (no place) reaches every provider of the service.
        var remote = await PublishAsync(client, "Conseil à distance", withPlace: false);
        Assert.Equal(2, (await OkAsync(await provider.GetAsync("/api/v1/requests/feed"))).GetProperty("items").GetArrayLength());

        // Five open requests at most (maxDemandesOuvertesParClient).
        for (var i = 0; i < 3; i++)
            await PublishAsync(client, $"Demande {i}");
        await ProblemAssert.IsAsync(await KeyedAsync(client, "/api/v1/requests", new
        {
            categoryId = await _api.CategoryAsync(Plumbing), title = "Une de trop", description = "x", currency = "XAF",
        }), (HttpStatusCode)429, "TOO_MANY_OPEN_REQUESTS");
        await ProblemAssert.IsAsync(await KeyedAsync(client, "/api/v1/requests", new
        {
            categoryId = await _api.CategoryAsync("Travaux"), title = "Parent", description = "x", currency = "XAF",
        }), HttpStatusCode.UnprocessableEntity, "CATEGORY_NOT_LEAF");
        var unknownPlace = await KeyedAsync(client, "/api/v1/requests", new
        {
            categoryId = await _api.CategoryAsync(Plumbing), place = "Partout", title = "Lieu inconnu", description = "x", currency = "XAF",
        });
        await ProblemAssert.IsAsync(unknownPlace, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED");

        // Past its (extended) end, the request expires; nothing can be selected any more.
        _api.Clock.Advance(TimeSpan.FromHours(97));
        await _api.RunTasksAsync();
        var signedIn = await _api.SignInAsync(clientSession);
        Assert.Equal("Expiree", (await OkAsync(await signedIn.GetAsync($"/api/v1/requests/{id}"))).GetProperty("status").GetString());
        // Its active proposals are not selected (section 2): selecting one is refused.
        await ProblemAssert.IsAsync(await KeyedAsync(signedIn, $"/api/v1/proposals/{proposal.GetProperty("id")}/select", null), HttpStatusCode.Conflict, "PROPOSAL_NOT_ACTIVE");
        var stale = await _api.SignInAsync(providerSession);
        Assert.Equal("NonRetenue", Assert.Single((await OkAsync(await stale.GetAsync("/api/v1/proposals/mine"))).GetProperty("items").EnumerateArray()).GetProperty("status").GetString());
        _ = remote;
    }
}
