using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ServNova.Integration.Tests.Api;

/// <summary>
/// Lot 4, règlement direct and commission (D53, D54): payments (EP-055 to EP-057, EP-121), commissions and mandate
/// (EP-059, EP-060, EP-122, EP-123), operator callbacks (EP-058), debits by the scheduled tasks.
/// </summary>
public sealed class PaymentTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Plumbing = "Travaux/Plomberie";
    private static readonly DateTimeOffset Tomorrow10 = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
    private ApiHost _api = null!;
    private Session _provider = null!;
    private Session _client = null!;
    private string _offer = null!;
    private Guid _brazzaville;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonElement.Parse(body);
    }

    /// <summary>EP-056 and EP-060 require an Idempotency-Key (contract, "Idempotence").</summary>
    private static Task<HttpResponseMessage> KeyedAsync(HttpClient http, string url, object body)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return http.SendAsync(message);
    }

    private HttpClient? _providerHttp;
    private HttpClient? _clientHttp;

    private HttpClient Provider => _providerHttp ??= _api.Authorized(_provider);

    private HttpClient Client => _clientHttp ??= _api.Authorized(_client);

    /// <summary>A provider with a published service and a Mobile Money number, and a client.</summary>
    private async Task PartiesAsync()
    {
        _provider = await _api.ProviderAsync(Plumbing);
        _brazzaville = await _api.CityAsync("Brazzaville");
        await OkAsync(await Provider.PatchAsJsonAsync("/api/v1/providers/me", new { mobileMoneyOperator = "MTN", mobileMoneyNumber = "+242061234541" }));
        var created = await OkAsync(await Provider.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Plumbing), title = "Réparation de fuite", description = "Intervention rapide.",
            type = "Service", modality = "ADomicile", pricingMode = "Fixe", price = new { amount = 15000, currency = "XAF" },
        }), HttpStatusCode.Created);
        _offer = created.GetProperty("id").GetString()!;
        await OkAsync(await Provider.PostAsync($"/api/v1/offers/{_offer}/publish", null));
        _client = await _api.SignUpAsync();
    }

    private async Task<HttpResponseMessage> OrderAndAcceptAsync(long? deposit)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/offers/{_offer}/orders")
        {
            Content = JsonContent.Create(new { address = "12 rue Mbochi", locationId = _brazzaville, plannedPaymentMode = "MobileMoney", details = "Fuite." }),
        };
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var order = await OkAsync(await Client.SendAsync(message), HttpStatusCode.Created);
        return await Provider.PostAsJsonAsync($"/api/v1/orders/{order.GetProperty("id")}/accept", new
        {
            price = new { amount = 15000, currency = "XAF" },
            deposit = deposit is { } d ? new { amount = d, currency = "XAF" } : null,
            startDate = _api.Clock.GetUtcNow().AddHours(1), description = "Remplacement du joint.",
        });
    }

    /// <summary>Order, accept, terms validated: the prestation is scheduled and its deposit (if any) expected.</summary>
    private async Task<string> PlannedAsync(long? deposit)
    {
        var prestation = await OkAsync(await OrderAndAcceptAsync(deposit), HttpStatusCode.Created);
        var id = prestation.GetProperty("id").GetString()!;
        await OkAsync(await Client.PostAsync($"/api/v1/prestations/{id}/conditions/accept", null));
        return id;
    }

    private async Task<JsonElement> PaymentAsync(HttpClient who, string prestation, string nature) =>
        (await OkAsync(await who.GetAsync($"/api/v1/prestations/{prestation}/payments"))).EnumerateArray().Single(p => p.GetProperty("nature").GetString() == nature);

    /// <summary>The client declares (cash) and the provider confirms the payment of the given nature.</summary>
    private async Task<JsonElement> SettleAsync(string prestation, string nature)
    {
        var id = (await PaymentAsync(Client, prestation, nature)).GetProperty("id").GetString();
        await OkAsync(await KeyedAsync(Client, $"/api/v1/payments/{id}/declare", new { mode = "Especes" }));
        return await OkAsync(await Provider.PostAsync($"/api/v1/payments/{id}/confirm", null));
    }

    /// <summary>Runs a prestation to its validation (deposit settled first, if any).</summary>
    private async Task<string> ValidatedAsync(long? deposit)
    {
        var id = await PlannedAsync(deposit);
        if (deposit is not null)
            await SettleAsync(id, "Acompte");
        await LaterAsync(TimeSpan.FromHours(2));
        await OkAsync(await Provider.PostAsync($"/api/v1/prestations/{id}/start", null));
        await OkAsync(await Provider.PostAsJsonAsync($"/api/v1/prestations/{id}/evidence", new { type = "Lien", url = "https://exemple.cg/photo" }), HttpStatusCode.Created);
        await OkAsync(await Provider.PostAsync($"/api/v1/prestations/{id}/complete", null));
        await OkAsync(await Client.PostAsync($"/api/v1/prestations/{id}/validate", null));
        return id;
    }

    private async Task LaterAsync(TimeSpan by)
    {
        _api.Clock.Advance(by);
        _providerHttp = await _api.SignInAsync(_provider);
        _clientHttp = await _api.SignInAsync(_client);
    }

    /// <summary>Two prestations with a deposit: four operations, the first two exempted, the third due.</summary>
    private async Task<(string Second, JsonElement DueDeposit)> ThirdOperationDueAsync()
    {
        await PartiesAsync();
        await ValidatedAsync(deposit: 5000);
        await SettleAsync((await FirstPrestationAsync()), "Solde");
        var second = await PlannedAsync(deposit: 5000);
        return (second, await SettleAsync(second, "Acompte"));
    }

    private async Task<string> FirstPrestationAsync()
    {
        var list = await OkAsync(await Client.GetAsync("/api/v1/prestations"));
        return list.GetProperty("items").EnumerateArray().Last().GetProperty("id").GetString()!;
    }

    [Fact]
    public async Task The_client_pays_the_provider_directly_and_only_the_provider_confirms()
    {
        await PartiesAsync();
        await ProblemAssert.HasFieldErrorAsync(await Provider.PatchAsJsonAsync("/api/v1/providers/me", new { mobileMoneyNumber = "0612" }), "mobileMoneyNumber", "INVALID");
        await ProblemAssert.HasFieldErrorAsync(await Provider.PatchAsJsonAsync("/api/v1/providers/me", new { mobileMoneyNumber = (string?)null }), "mobileMoneyNumber", "REQUIRED");
        var id = await PlannedAsync(deposit: 5000);

        // The deposit is expected at planning; the client sees where to send Mobile Money while it is owed.
        var detail = await OkAsync(await Client.GetAsync($"/api/v1/prestations/{id}"));
        var deposit = Assert.Single(detail.GetProperty("payments").EnumerateArray());
        Assert.Equal("Acompte", deposit.GetProperty("nature").GetString());
        Assert.Equal("Attendu", deposit.GetProperty("status").GetString());
        Assert.Equal(5000, deposit.GetProperty("amount").GetProperty("amount").GetInt64());
        Assert.Equal("payer", deposit.GetProperty("role").GetString());
        Assert.Equal("+242061234541", deposit.GetProperty("payeeAccount").GetProperty("number").GetString());
        Assert.Equal(JsonValueKind.Null, deposit.GetProperty("commission").ValueKind);
        var paymentId = deposit.GetProperty("id").GetString();

        // Guards: wrong actor, wrong state, missing operator; a stranger does not see the payment.
        await ProblemAssert.IsAsync(await Provider.PostAsync($"/api/v1/payments/{paymentId}/confirm", null), HttpStatusCode.Conflict, "PAYMENT_NOT_ALLOWED_STATE");
        await ProblemAssert.IsAsync(await KeyedAsync(Provider, $"/api/v1/payments/{paymentId}/declare", new { mode = "Especes" }), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.HasFieldErrorAsync(await KeyedAsync(Client, $"/api/v1/payments/{paymentId}/declare", new { mode = "MobileMoney" }), "operator", "REQUIRED");
        var stranger = _api.Authorized(await _api.SignUpAsync());
        await ProblemAssert.IsAsync(await KeyedAsync(stranger, $"/api/v1/payments/{paymentId}/declare", new { mode = "Especes" }), HttpStatusCode.NotFound, "NOT_FOUND");
        await ProblemAssert.IsAsync(await stranger.GetAsync($"/api/v1/prestations/{id}/payments"), HttpStatusCode.NotFound, "NOT_FOUND");

        await ProblemAssert.HasFieldErrorAsync(await Client.PostAsJsonAsync($"/api/v1/payments/{paymentId}/declare", new { mode = "Especes" }), "Idempotency-Key", "REQUIRED");

        // Declared, « rien reçu », declared again, then confirmed by the provider only.
        var declared = await OkAsync(await KeyedAsync(Client, $"/api/v1/payments/{paymentId}/declare", new { mode = "MobileMoney", @operator = "MTN" }));
        Assert.Equal("Declare", declared.GetProperty("status").GetString());
        await ProblemAssert.IsAsync(await Client.PostAsync($"/api/v1/payments/{paymentId}/confirm", null), HttpStatusCode.Forbidden, "NOT_BENEFICIARY");
        Assert.Equal("Conteste", (await OkAsync(await Provider.PostAsync($"/api/v1/payments/{paymentId}/not-received", null))).GetProperty("status").GetString());
        await OkAsync(await KeyedAsync(Client, $"/api/v1/payments/{paymentId}/declare", new { mode = "MobileMoney", @operator = "MTN" }));
        var confirmed = await OkAsync(await Provider.PostAsync($"/api/v1/payments/{paymentId}/confirm", null));
        Assert.Equal("Confirme", confirmed.GetProperty("status").GetString());
        Assert.Equal("beneficiary", confirmed.GetProperty("role").GetString());
        var commission = confirmed.GetProperty("commission");
        Assert.Equal("Exoneree", commission.GetProperty("status").GetString());
        Assert.Equal(250, commission.GetProperty("amount").GetProperty("amount").GetInt64());
        Assert.Equal(1, commission.GetProperty("rank").GetInt32());

        // Once paid, the number is masked again; the commission stays hidden from the client.
        var seen = await PaymentAsync(Client, id, "Acompte");
        Assert.True(seen.GetProperty("payeeAccount").GetProperty("masked").GetBoolean());
        Assert.Equal("06 ••• •• 41", seen.GetProperty("payeeAccount").GetProperty("number").GetString());
        Assert.Equal(JsonValueKind.Null, seen.GetProperty("commission").ValueKind);
        var notifications = await OkAsync(await Client.GetAsync("/api/v1/notifications"));
        Assert.Contains(notifications.GetProperty("items").EnumerateArray(), n => n.GetProperty("type").GetString() == "PaiementNonRecu");

        // The start is now allowed; the balance is expected at the validation.
        await LaterAsync(TimeSpan.FromHours(2));
        await OkAsync(await Provider.PostAsync($"/api/v1/prestations/{id}/start", null));
        await OkAsync(await Provider.PostAsJsonAsync($"/api/v1/prestations/{id}/evidence", new { type = "Lien", url = "https://exemple.cg/photo" }), HttpStatusCode.Created);
        await OkAsync(await Provider.PostAsync($"/api/v1/prestations/{id}/complete", null));
        await OkAsync(await Client.PostAsync($"/api/v1/prestations/{id}/validate", null));
        var balance = await PaymentAsync(Client, id, "Solde");
        Assert.Equal(10000, balance.GetProperty("amount").GetProperty("amount").GetInt64());
        Assert.Equal("Attendu", balance.GetProperty("status").GetString());
    }

    [Fact]
    public async Task The_third_operation_is_due_blocks_without_mandate_and_is_collected_once_approved()
    {
        var (_, due) = await ThirdOperationDueAsync();
        var commission = due.GetProperty("commission");
        Assert.Equal("Due", commission.GetProperty("status").GetString());
        Assert.Equal(3, commission.GetProperty("rank").GetInt32());
        Assert.Equal(250, commission.GetProperty("amount").GetProperty("amount").GetInt64());

        var overview = await OkAsync(await Provider.GetAsync("/api/v1/me/commissions"));
        Assert.Equal(2, overview.GetProperty("exemptionsUsed").GetInt32());
        Assert.Equal(2, overview.GetProperty("exemptionsTotal").GetInt32());
        Assert.True(overview.GetProperty("blocked").GetBoolean());
        Assert.Equal("NonDemande", overview.GetProperty("mandate").GetProperty("status").GetString());
        Assert.Equal(3, overview.GetProperty("items").GetArrayLength());
        await ProblemAssert.IsAsync(await OrderAndAcceptAsync(null), HttpStatusCode.Conflict, "COMMISSION_UNPAID");
        await ProblemAssert.IsAsync(await Client.GetAsync("/api/v1/me/commissions"), HttpStatusCode.Forbidden, "FORBIDDEN");

        // The mandate goes to the (simulated) operator; the number is kept masked.
        await ProblemAssert.HasFieldErrorAsync(await KeyedAsync(Provider, "/api/v1/me/mandate", new { @operator = "MTN", phone = "0612" }), "phone", "INVALID");
        var mandate = await OkAsync(await KeyedAsync(Provider, "/api/v1/me/mandate", new { @operator = "MTN", phone = "+242 06 123 45 67" }), HttpStatusCode.Accepted);
        Assert.Equal("EnAttenteApprobation", mandate.GetProperty("status").GetString());
        Assert.Equal("06 ••• •• 67", mandate.GetProperty("maskedNumber").GetString());
        await ProblemAssert.IsAsync(await KeyedAsync(Provider, "/api/v1/me/mandate", new { @operator = "Airtel", phone = "+242051234567" }), HttpStatusCode.Conflict, "MANDATE_ALREADY_ACTIVE");

        await _api.RunTasksAsync(); // the operator approves
        await _api.RunTasksAsync(); // the debit is sent, then succeeds
        Assert.Equal("Approuve", (await OkAsync(await Provider.GetAsync("/api/v1/me/mandate"))).GetProperty("status").GetString());
        overview = await OkAsync(await Provider.GetAsync("/api/v1/me/commissions?status=Reglee"));
        var settled = Assert.Single(overview.GetProperty("items").EnumerateArray());
        Assert.Equal("Reussi", settled.GetProperty("lastCollection").GetProperty("status").GetString());
        Assert.False(overview.GetProperty("blocked").GetBoolean());
        await OkAsync(await OrderAndAcceptAsync(null), HttpStatusCode.Created);

        // Supervision: payments.supervise only.
        await ProblemAssert.IsAsync(await Provider.GetAsync("/api/v1/admin/commissions"), HttpStatusCode.Forbidden, "FORBIDDEN");
        var admin = await _api.SignUpAsync();
        await _api.GrantAsync(admin, "payments.supervise");
        var all = await OkAsync(await (await _api.SignInAsync(admin)).GetAsync("/api/v1/admin/commissions"));
        Assert.Contains(all.GetProperty("items").EnumerateArray(), c => c.GetProperty("beneficiaryName").GetString() == "Atelier Test");
    }

    [Fact]
    public async Task Failed_debits_are_retried_and_block_after_the_regularisation_delay()
    {
        await ThirdOperationDueAsync();
        await OkAsync(await KeyedAsync(Provider, "/api/v1/me/mandate", new { @operator = "Airtel", phone = "+242051234598" }), HttpStatusCode.Accepted);
        await _api.RunTasksAsync();
        await _api.RunTasksAsync();
        var overview = await OkAsync(await Provider.GetAsync("/api/v1/me/commissions?status=Due"));
        var last = Assert.Single(overview.GetProperty("items").EnumerateArray()).GetProperty("lastCollection");
        Assert.Equal("Echoue", last.GetProperty("status").GetString());
        Assert.Equal("solde insuffisant", last.GetProperty("cause").GetString());
        Assert.False(overview.GetProperty("blocked").GetBoolean()); // an approved mandate: delaiRegularisation to pay

        await LaterAsync(TimeSpan.FromHours(25));
        await _api.RunTasksAsync();
        await using (var db = _api.NewContext())
            Assert.Equal(2, await db.Collections.CountAsync());

        await LaterAsync(TimeSpan.FromDays(7));
        Assert.True((await OkAsync(await Provider.GetAsync("/api/v1/me/commissions"))).GetProperty("blocked").GetBoolean());
        await ProblemAssert.IsAsync(await OrderAndAcceptAsync(null), HttpStatusCode.Conflict, "COMMISSION_UNPAID");
    }

    [Fact]
    public async Task Operator_callbacks_must_be_signed_and_a_replay_has_no_effect()
    {
        await PartiesAsync();
        await OkAsync(await KeyedAsync(Provider, "/api/v1/me/mandate", new { @operator = "MTN", phone = "+242061234567" }), HttpStatusCode.Accepted);
        string reference;
        await using (var db = _api.NewContext())
            reference = (await db.Mandates.SingleAsync()).OperatorReference!;
        var body = JsonSerializer.Serialize(new { id = "evt-1", type = "mandate.approved", reference });
        var anonymous = _api.CreateClient();

        HttpRequestMessage Callback(string op, string signature)
        {
            var message = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/webhooks/mobile-money/{op}") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            message.Headers.Add("X-Signature", signature);
            return message;
        }

        var signature = ServNova.Modules.Payments.Features.OperatorWebhookEndpoint.Sign(ApiHost.WebhookSecret, body);
        var forged = (signature[0] == '0' ? "1" : "0") + signature[1..]; // always different, whatever the signature starts with
        await ProblemAssert.IsAsync(await anonymous.SendAsync(Callback("mtn", forged)), HttpStatusCode.Unauthorized, "SIGNATURE_INVALID");
        await ProblemAssert.IsAsync(await anonymous.SendAsync(Callback("orange", signature)), HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.Equal(HttpStatusCode.NoContent, (await anonymous.SendAsync(Callback("mtn", signature))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await anonymous.SendAsync(Callback("mtn", signature))).StatusCode);

        await using (var db = _api.NewContext())
        {
            Assert.Equal(ServNova.Modules.Payments.Domain.MandateStatus.Approuve, (await db.Mandates.SingleAsync()).Status);
            Assert.Equal(1, await db.WebhookEvents.CountAsync());
        }

        var notifications = await OkAsync(await Provider.GetAsync("/api/v1/notifications"));
        Assert.Single(notifications.GetProperty("items").EnumerateArray(), n => n.GetProperty("type").GetString() == "MandatApprouve");
    }
}
