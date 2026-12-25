using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ServNova.Integration.Tests.Api;

/// <summary>
/// D91: the quote of tools and materials, in the terms of an order (EP-052) and in a proposal (EP-044, EP-045, EP-050),
/// and the supplementary quotes of a prestation (EP-140 to EP-143) with their payment and commission.
/// </summary>
public sealed class QuoteTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Plumbing = "Travaux/Plomberie";
    private ApiHost _api = null!;
    private Session _providerSession = null!;
    private Session _clientSession = null!;
    private HttpClient _provider = null!;
    private HttpClient _client = null!;

    /// <summary>Two seals at 1 500 and one siphon at 4 000: 7 000.</summary>
    private static readonly object[] Articles =
    [
        new { designation = "Joint", quantity = 2, unitPrice = new { amount = 1500, currency = "XAF" } },
        new { designation = "Siphon", quantity = 1, unitPrice = new { amount = 4000 } },
    ];

    public async Task InitializeAsync()
    {
        _api = await ApiHost.StartAsync(postgres);
        _providerSession = await _api.ProviderAsync(Plumbing);
        _clientSession = await _api.SignUpAsync();
        _provider = _api.Authorized(_providerSession);
        _client = _api.Authorized(_clientSession);
    }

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

    private static long Amount(JsonElement money) => money.GetProperty("amount").GetInt64();

    private async Task<string> OrderAsync()
    {
        var offer = await OkAsync(await _provider.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Plumbing), title = "Réparation de fuite", description = "Intervention rapide.",
            type = "Service", modality = "ADistance", pricingMode = "Fixe", price = new { amount = 15000, currency = "XAF" },
        }), HttpStatusCode.Created);
        await OkAsync(await _provider.PostAsync($"/api/v1/offers/{offer.GetProperty("id")}/publish", null));
        var order = await OkAsync(await KeyedAsync(_client, $"/api/v1/offers/{offer.GetProperty("id")}/orders", new { plannedPaymentMode = "Especes" }), HttpStatusCode.Created);
        return order.GetProperty("id").GetString()!;
    }

    private Task<HttpResponseMessage> AcceptAsync(string order, long price, long? deposit, object[]? quote) =>
        _provider.PostAsJsonAsync($"/api/v1/orders/{order}/accept", new
        {
            price = new { amount = price }, deposit = deposit is { } d ? new { amount = d } : null,
            startDate = _api.Clock.GetUtcNow().AddHours(1), description = "Remplacement du joint et du siphon.", quote,
        });

    /// <summary>A scheduled prestation at 15 000 with no deposit, unless said otherwise.</summary>
    private async Task<string> ScheduledAsync(long? deposit = null, object[]? quote = null)
    {
        var id = (await OkAsync(await AcceptAsync(await OrderAsync(), 15000, deposit, quote), HttpStatusCode.Created)).GetProperty("id").GetString()!;
        await OkAsync(await _client.PostAsync($"/api/v1/prestations/{id}/conditions/accept", null));
        return id;
    }

    private Task<HttpResponseMessage> SendQuoteAsync(string prestation, string reason = "Tuyau percé derrière le mur")
    {
        _api.Clock.Advance(TimeSpan.FromSeconds(1)); // the quotes are listed by date
        return KeyedAsync(_provider, $"/api/v1/prestations/{prestation}/quotes", new { reason, quote = Articles });
    }

    private async Task<List<JsonElement>> PaymentsAsync(string prestation) =>
        (await OkAsync(await _client.GetAsync($"/api/v1/prestations/{prestation}/payments"))).EnumerateArray().ToList();

    private async Task<string?> OnlyQuoteStatusAsync(string prestation) =>
        Assert.Single((await OkAsync(await _client.GetAsync($"/api/v1/prestations/{prestation}"))).GetProperty("supplementaryQuotes").EnumerateArray())
            .GetProperty("status").GetString();

    private async Task StartAsync(string prestation)
    {
        _api.Clock.Advance(TimeSpan.FromHours(2));
        _provider = await _api.SignInAsync(_providerSession);
        _client = await _api.SignInAsync(_clientSession);
        await OkAsync(await _provider.PostAsync($"/api/v1/prestations/{prestation}/start", null));
    }

    [Fact]
    public async Task The_terms_of_an_order_detail_the_articles_that_the_deposit_pays_for()
    {
        var order = await OrderAsync();
        await ProblemAssert.IsAsync(await AcceptAsync(order, 15000, 7001, Articles), HttpStatusCode.UnprocessableEntity, "DEPOSIT_EXCEEDS_QUOTE");
        await ProblemAssert.IsAsync(await AcceptAsync(order, 6000, null, Articles), HttpStatusCode.UnprocessableEntity, "QUOTE_EXCEEDS_PRICE");
        await ProblemAssert.HasFieldErrorAsync(await AcceptAsync(order, 15000, null, [new { designation = "Joint", quantity = 0, unitPrice = new { amount = 5 } }]), "quote.quantity", "OUT_OF_RANGE");
        await ProblemAssert.HasFieldErrorAsync(await AcceptAsync(order, 15000, null, [new { designation = "Joint", quantity = 1, unitPrice = new { amount = 5, currency = "XOF" } }]), "quote.unitPrice", "NOT_ALLOWED");

        var id = (await OkAsync(await AcceptAsync(order, 15000, 7000, Articles), HttpStatusCode.Created)).GetProperty("id").GetString();
        // The client reads the articles before validating the terms.
        var seen = (await OkAsync(await _client.GetAsync($"/api/v1/prestations/{id}"))).GetProperty("terms").GetProperty("quote");
        Assert.Equal(7000, Amount(seen.GetProperty("total")));
        Assert.Equal(["Joint", "Siphon"], seen.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("designation").GetString()));
        Assert.Equal(3000, Amount(seen.GetProperty("lines")[0].GetProperty("total")));
    }

    [Fact]
    public async Task A_proposal_carries_its_quote_to_the_prestation()
    {
        var request = (await OkAsync(await KeyedAsync(_client, "/api/v1/requests", new
        {
            categoryId = await _api.CategoryAsync(Plumbing), title = "Fuite", description = "L'eau coule.", currency = "XAF",
        }), HttpStatusCode.Created)).GetProperty("requestId").GetString();
        await ProblemAssert.IsAsync(await KeyedAsync(_provider, $"/api/v1/requests/{request}/proposals", new { price = new { amount = 15000 }, deposit = new { amount = 8000 }, quote = Articles }),
            HttpStatusCode.UnprocessableEntity, "DEPOSIT_EXCEEDS_QUOTE");
        var proposal = await OkAsync(await KeyedAsync(_provider, $"/api/v1/requests/{request}/proposals",
            new { price = new { amount = 15000 }, deposit = new { amount = 5000 }, quote = Articles }), HttpStatusCode.Created);
        var url = $"/api/v1/proposals/{proposal.GetProperty("id")}";

        // Left out, the quote stays; sent, it replaces the whole list.
        var kept = await OkAsync(await _provider.PatchAsJsonAsync(url, new { price = new { amount = 16000 } }));
        Assert.Equal(7000, Amount(kept.GetProperty("quote").GetProperty("total")));
        var cleared = await OkAsync(await _provider.PatchAsJsonAsync(url, new { quote = Array.Empty<object>() }));
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("quote").ValueKind);
        await OkAsync(await _provider.PatchAsJsonAsync(url, new { quote = Articles }));
        var replaced = await OkAsync(await _provider.PatchAsJsonAsync(url, new { quote = new object[] { new { designation = "Kit complet", quantity = 1, unitPrice = new { amount = 6000 } } } }));
        Assert.Equal("Kit complet", Assert.Single(replaced.GetProperty("quote").GetProperty("lines").EnumerateArray()).GetProperty("designation").GetString());

        var received = await OkAsync(await _client.GetAsync($"/api/v1/requests/{request}/proposals"));
        Assert.Equal(6000, Amount(received.GetProperty("items")[0].GetProperty("proposal").GetProperty("quote").GetProperty("total")));
        var prestation = await OkAsync(await KeyedAsync(_client, $"{url}/select", null), HttpStatusCode.Created);
        Assert.Equal(6000, Amount(prestation.GetProperty("terms").GetProperty("quote").GetProperty("total")));
    }

    [Fact]
    public async Task An_accepted_supplementary_quote_is_paid_on_top_of_the_price_and_carries_the_commission()
    {
        var id = await ScheduledAsync();
        await StartAsync(id);
        await ProblemAssert.IsAsync(await KeyedAsync(_client, $"/api/v1/prestations/{id}/quotes", new { reason = "x", quote = Articles }), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.HasFieldErrorAsync(await KeyedAsync(_provider, $"/api/v1/prestations/{id}/quotes", new { reason = "x", quote = Array.Empty<object>() }), "quote", "REQUIRED");
        var quote = await OkAsync(await SendQuoteAsync(id), HttpStatusCode.Created);
        var url = $"/api/v1/prestations/{id}/quotes/{quote.GetProperty("id")}";
        await ProblemAssert.IsAsync(await SendQuoteAsync(id), HttpStatusCode.Conflict, "QUOTE_PENDING");
        await ProblemAssert.IsAsync(await _provider.PostAsync($"{url}/accept", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        var stranger = _api.Authorized(await _api.SignUpAsync());
        await ProblemAssert.IsAsync(await stranger.PostAsync($"{url}/accept", null), HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.Empty(await PaymentsAsync(id)); // nothing is owed before the client agrees

        Assert.Equal("Accepte", (await OkAsync(await _client.PostAsync($"{url}/accept", null))).GetProperty("status").GetString());
        await ProblemAssert.IsAsync(await _client.PostAsync($"{url}/accept", null), HttpStatusCode.Conflict, "QUOTE_NOT_PENDING");
        var payment = Assert.Single(await PaymentsAsync(id));
        Assert.Equal(("Complement", 7000L), (payment.GetProperty("nature").GetString(), Amount(payment.GetProperty("amount"))));
        Assert.Equal(quote.GetProperty("id").GetString(), payment.GetProperty("quoteId").GetString());

        // A second accepted quote has its own payment.
        var second = await OkAsync(await SendQuoteAsync(id, "Colle"), HttpStatusCode.Created);
        await OkAsync(await _client.PostAsync($"/api/v1/prestations/{id}/quotes/{second.GetProperty("id")}/accept", null));
        Assert.Equal(2, (await PaymentsAsync(id)).Count);

        // Settled like the others: declared, confirmed, with the 5 % commission on its amount.
        await OkAsync(await KeyedAsync(_client, $"/api/v1/payments/{payment.GetProperty("id")}/declare", new { mode = "Especes" }));
        var confirmed = await OkAsync(await _provider.PostAsync($"/api/v1/payments/{payment.GetProperty("id")}/confirm", null));
        Assert.Equal(7000, Amount(confirmed.GetProperty("commission").GetProperty("base")));
        Assert.Equal(1, confirmed.GetProperty("commission").GetProperty("rank").GetInt32());

        // The agreed price does not move, and the balance stays the agreed one.
        await OkAsync(await _provider.PostAsJsonAsync($"/api/v1/prestations/{id}/evidence", new { type = "Lien", url = "https://exemple.cg/photo" }), HttpStatusCode.Created);
        await OkAsync(await _provider.PostAsync($"/api/v1/prestations/{id}/complete", null));
        var validated = await OkAsync(await _client.PostAsync($"/api/v1/prestations/{id}/validate", null));
        Assert.Equal(15000, Amount(validated.GetProperty("terms").GetProperty("price")));
        Assert.Equal(15000, Amount((await PaymentsAsync(id)).Single(p => p.GetProperty("nature").GetString() == "Solde").GetProperty("amount")));
        await ProblemAssert.IsAsync(await SendQuoteAsync(id), HttpStatusCode.Conflict, "INVALID_TRANSITION");

        var types = (await OkAsync(await _provider.GetAsync("/api/v1/notifications"))).GetProperty("items").EnumerateArray().Select(n => n.GetProperty("type").GetString());
        Assert.Contains("DevisAccepte", types);
    }

    [Fact]
    public async Task A_refused_withdrawn_or_lapsed_quote_owes_nothing()
    {
        var id = await ScheduledAsync();
        var refused = await OkAsync(await SendQuoteAsync(id), HttpStatusCode.Created);
        var answer = await OkAsync(await _client.PostAsJsonAsync($"/api/v1/prestations/{id}/quotes/{refused.GetProperty("id")}/refuse", new { reason = "Trop cher" }));
        Assert.Equal(("Refuse", "Trop cher"), (answer.GetProperty("status").GetString(), answer.GetProperty("refusalReason").GetString()));
        var withdrawn = await OkAsync(await SendQuoteAsync(id), HttpStatusCode.Created);
        await ProblemAssert.IsAsync(await _client.PostAsync($"/api/v1/prestations/{id}/quotes/{withdrawn.GetProperty("id")}/withdraw", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        await OkAsync(await _provider.PostAsync($"/api/v1/prestations/{id}/quotes/{withdrawn.GetProperty("id")}/withdraw", null));

        // Revoked before the answer: the last quote lapses.
        var pending = await OkAsync(await SendQuoteAsync(id), HttpStatusCode.Created);
        await OkAsync(await _client.PostAsJsonAsync($"/api/v1/prestations/{id}/revoke", new { reason = "Empêchement" }));
        var quotes = (await OkAsync(await _client.GetAsync($"/api/v1/prestations/{id}"))).GetProperty("supplementaryQuotes").EnumerateArray();
        Assert.Equal(["Refuse", "Retire", "Caduc"], quotes.Select(q => q.GetProperty("status").GetString()));
        await ProblemAssert.IsAsync(await _client.PostAsync($"/api/v1/prestations/{id}/quotes/{pending.GetProperty("id")}/accept", null), HttpStatusCode.Conflict, "QUOTE_NOT_PENDING");
        Assert.Empty(await PaymentsAsync(id));
    }

    [Fact]
    public async Task A_quote_lapses_when_the_work_is_completed_or_contested()
    {
        var completed = await ScheduledAsync();
        await StartAsync(completed);
        await OkAsync(await SendQuoteAsync(completed), HttpStatusCode.Created);
        await OkAsync(await _provider.PostAsJsonAsync($"/api/v1/prestations/{completed}/evidence", new { type = "Lien", url = "https://exemple.cg/photo" }), HttpStatusCode.Created);
        await OkAsync(await _provider.PostAsync($"/api/v1/prestations/{completed}/complete", null));
        Assert.Equal("Caduc", await OnlyQuoteStatusAsync(completed));

        var contested = await ScheduledAsync();
        await StartAsync(contested);
        await OkAsync(await SendQuoteAsync(contested), HttpStatusCode.Created);
        await OkAsync(await KeyedAsync(_client, $"/api/v1/prestations/{contested}/disputes", new { reason = "Retard", description = "Rien n'avance." }), HttpStatusCode.Created);
        Assert.Equal("Caduc", await OnlyQuoteStatusAsync(contested));
    }
}
