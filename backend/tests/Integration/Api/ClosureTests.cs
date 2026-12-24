using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ServNova.Integration.Tests.Api;

/// <summary>
/// Lot 5, closing of the prestation (D76): automatic validation, disputes and the administrator's decision
/// (EP-070 to EP-077), cross reviews (EP-073) and the provider's rating (EP-019, EP-020).
/// </summary>
public sealed class ClosureTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Plumbing = "Travaux/Plomberie";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 1, 2, 3, 4];
    private ApiHost _api = null!;
    private Session _provider = null!;
    private Session _client = null!;
    private string _offer = null!;
    private Guid _brazzaville;
    private HttpClient? _providerHttp;
    private HttpClient? _clientHttp;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private HttpClient Provider => _providerHttp ??= _api.Authorized(_provider);

    private HttpClient Client => _clientHttp ??= _api.Authorized(_client);

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonElement.Parse(body);
    }

    private static Task<HttpResponseMessage> KeyedAsync(HttpClient http, string url, object body)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return http.SendAsync(message);
    }

    private async Task PartiesAsync()
    {
        _provider = await _api.ProviderAsync(Plumbing);
        _brazzaville = await _api.CityAsync("Brazzaville");
        var created = await OkAsync(await Provider.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Plumbing), title = "Réparation de fuite", description = "Intervention rapide.",
            type = "Service", modality = "ADomicile", pricingMode = "Fixe", price = new { amount = 15000, currency = "XAF" },
        }), HttpStatusCode.Created);
        _offer = created.GetProperty("id").GetString()!;
        await OkAsync(await Provider.PostAsync($"/api/v1/offers/{_offer}/publish", null));
        _client = await _api.SignUpAsync(displayName: "Awa Cliente");
    }

    /// <summary>Ordered, accepted, terms validated, started and completed: the prestation waits for the client's validation.</summary>
    private async Task<string> CompletedAsync()
    {
        var order = await OkAsync(await KeyedAsync(Client, $"/api/v1/offers/{_offer}/orders",
            new { address = "12 rue Mbochi", locationId = _brazzaville, plannedPaymentMode = "Especes", details = "Fuite." }), HttpStatusCode.Created);
        var prestation = await OkAsync(await Provider.PostAsJsonAsync($"/api/v1/orders/{order.GetProperty("id")}/accept", new
        {
            price = new { amount = 15000, currency = "XAF" }, startDate = _api.Clock.GetUtcNow().AddHours(1), description = "Remplacement du joint.",
        }), HttpStatusCode.Created);
        var id = prestation.GetProperty("id").GetString()!;
        await OkAsync(await Client.PostAsync($"/api/v1/prestations/{id}/conditions/accept", null));
        await LaterAsync(TimeSpan.FromHours(2));
        await OkAsync(await Provider.PostAsync($"/api/v1/prestations/{id}/start", null));
        await OkAsync(await Provider.PostAsJsonAsync($"/api/v1/prestations/{id}/evidence", new { type = "Lien", url = "https://exemple.cg/photo" }), HttpStatusCode.Created);
        await OkAsync(await Provider.PostAsync($"/api/v1/prestations/{id}/complete", null));
        return id;
    }

    private async Task LaterAsync(TimeSpan by)
    {
        _api.Clock.Advance(by);
        _providerHttp = await _api.SignInAsync(_provider);
        _clientHttp = await _api.SignInAsync(_client);
    }

    private async Task<string> PieceAsync(HttpClient who)
    {
        var file = new ByteArrayContent(Png);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var form = new MultipartFormDataContent { { new StringContent("PieceLitige"), "purpose" }, { file, "file", "fuite.png" } };
        return (await OkAsync(await who.PostAsync("/api/v1/files", form), HttpStatusCode.Created)).GetProperty("fileId").GetString()!;
    }

    private async Task<HttpClient> AdminAsync()
    {
        var admin = await _api.SignUpAsync(displayName: "Admin Litiges");
        await _api.GrantAsync(admin, "disputes.resolve");
        return _api.Authorized(admin);
    }

    private async Task<JsonElement> PrestationAsync(HttpClient who, string id) => await OkAsync(await who.GetAsync($"/api/v1/prestations/{id}"));

    private static async Task<bool> NotifiedAsync(HttpClient who, string type) =>
        (await OkAsync(await who.GetAsync("/api/v1/notifications"))).GetProperty("items").EnumerateArray().Any(n => n.GetProperty("type").GetString() == type);

    [Fact]
    public async Task A_completed_prestation_not_contested_in_time_is_validated_and_both_parties_rate_each_other()
    {
        await PartiesAsync();
        var id = await CompletedAsync();
        // Too early: nothing happens, and a review is refused before the validation.
        await _api.RunTasksAsync();
        Assert.Equal("Terminee", (await PrestationAsync(Client, id)).GetProperty("status").GetString());
        await ProblemAssert.IsAsync(await Client.PostAsJsonAsync($"/api/v1/prestations/{id}/reviews", new { rating = 5 }), HttpStatusCode.Conflict, "PRESTATION_NOT_VALIDATED");

        await LaterAsync(TimeSpan.FromHours(73)); // fenetreContestation = 72 h
        await _api.RunTasksAsync();
        var validated = await PrestationAsync(Client, id);
        Assert.Equal("Validee", validated.GetProperty("status").GetString());
        Assert.True(validated.GetProperty("review").GetProperty("canReview").GetBoolean());
        Assert.True(await NotifiedAsync(Provider, "PrestationConfirmee"));

        var review = await OkAsync(await Client.PostAsJsonAsync($"/api/v1/prestations/{id}/reviews", new { rating = 4, comment = "  Travail propre.  " }), HttpStatusCode.Created);
        Assert.Equal("client", review.GetProperty("author").GetString());
        Assert.Equal("Travail propre.", review.GetProperty("comment").GetString());
        await ProblemAssert.IsAsync(await Client.PostAsJsonAsync($"/api/v1/prestations/{id}/reviews", new { rating = 5 }), HttpStatusCode.Conflict, "REVIEW_ALREADY_SUBMITTED");
        await ProblemAssert.HasFieldErrorAsync(await Provider.PostAsJsonAsync($"/api/v1/prestations/{id}/reviews", new { rating = 6 }), "rating", "OUT_OF_RANGE");
        await OkAsync(await Provider.PostAsJsonAsync($"/api/v1/prestations/{id}/reviews", new { rating = 5 }), HttpStatusCode.Created);
        Assert.True(await NotifiedAsync(Provider, "EvaluationRecue"));

        var seen = (await PrestationAsync(Provider, id)).GetProperty("review");
        Assert.Equal(5, seen.GetProperty("mine").GetProperty("rating").GetInt32());
        Assert.Equal(4, seen.GetProperty("received").GetProperty("rating").GetInt32());
        Assert.False(seen.GetProperty("canReview").GetBoolean());

        // The provider's rating is public; the author shows by display name only.
        var anonymous = _api.CreateClient();
        var profile = await OkAsync(await anonymous.GetAsync($"/api/v1/providers/{_provider.UserId}"));
        Assert.Equal(4m, profile.GetProperty("rating").GetDecimal());
        Assert.Equal(1, profile.GetProperty("reviewCount").GetInt32());
        var reviews = await OkAsync(await anonymous.GetAsync($"/api/v1/providers/{_provider.UserId}/reviews"));
        var item = Assert.Single(reviews.GetProperty("items").EnumerateArray());
        Assert.Equal("Awa Cliente", item.GetProperty("authorName").GetString());
        var search = await OkAsync(await anonymous.GetAsync("/api/v1/offers?sort=rating"));
        Assert.Equal(4m, search.GetProperty("items")[0].GetProperty("provider").GetProperty("rating").GetDecimal());

        // A stranger cannot rate.
        var stranger = _api.Authorized(await _api.SignUpAsync());
        await ProblemAssert.IsAsync(await stranger.PostAsJsonAsync($"/api/v1/prestations/{id}/reviews", new { rating = 1 }), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task A_review_after_the_window_is_refused()
    {
        await PartiesAsync();
        var id = await CompletedAsync();
        await OkAsync(await Client.PostAsync($"/api/v1/prestations/{id}/validate", null));
        await LaterAsync(TimeSpan.FromDays(8)); // fenetreEvaluation = 7 days
        await ProblemAssert.IsAsync(await Client.PostAsJsonAsync($"/api/v1/prestations/{id}/reviews", new { rating = 3 }), HttpStatusCode.Conflict, "REVIEW_WINDOW_CLOSED");
        Assert.False((await PrestationAsync(Client, id)).GetProperty("review").GetProperty("canReview").GetBoolean());
    }

    [Fact]
    public async Task The_client_contests_with_pieces_the_provider_answers_and_the_administrator_revokes()
    {
        await PartiesAsync();
        var id = await CompletedAsync();
        // Once completed, only the client contests.
        await ProblemAssert.IsAsync(await KeyedAsync(Provider, $"/api/v1/prestations/{id}/disputes", new { reason = "Autre", description = "x" }), HttpStatusCode.Forbidden, "FORBIDDEN");
        var piece = await PieceAsync(Client);
        await ProblemAssert.IsAsync(await KeyedAsync(Provider, $"/api/v1/prestations/{id}/disputes", new { reason = "Autre", description = "x", evidenceFileIds = new[] { piece } }),
            HttpStatusCode.Forbidden, "FILE_NOT_OWNED");

        var dispute = await OkAsync(await KeyedAsync(Client, $"/api/v1/prestations/{id}/disputes",
            new { reason = "NonConforme", description = "La fuite continue.", evidenceFileIds = new[] { piece } }), HttpStatusCode.Created);
        Assert.Equal("Ouvert", dispute.GetProperty("status").GetString());
        Assert.Equal("client", dispute.GetProperty("openedBy").GetString());
        Assert.Equal("fuite.png", dispute.GetProperty("evidence")[0].GetProperty("fileName").GetString());
        var disputeId = dispute.GetProperty("id").GetString();
        await ProblemAssert.IsAsync(await KeyedAsync(Client, $"/api/v1/prestations/{id}/disputes", new { reason = "Retard", description = "Encore." }), HttpStatusCode.Conflict, "DISPUTE_ALREADY_OPEN");

        // The automatic validation no longer applies; the provider is told and answers with a link.
        await LaterAsync(TimeSpan.FromHours(80));
        await _api.RunTasksAsync();
        var contested = await PrestationAsync(Provider, id);
        Assert.Equal("Contestee", contested.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, contested.GetProperty("dispute").GetProperty("clientName").ValueKind);
        Assert.True(await NotifiedAsync(Provider, "LitigeOuvert"));
        await OkAsync(await Provider.PostAsJsonAsync($"/api/v1/disputes/{disputeId}/evidence", new { link = "https://exemple.cg/video", description = "Vidéo après réparation" }), HttpStatusCode.Created);
        await ProblemAssert.HasFieldErrorAsync(await Provider.PostAsJsonAsync($"/api/v1/disputes/{disputeId}/evidence", new { link = "http://exemple.cg" }), "link", "INVALID");
        var stranger = _api.Authorized(await _api.SignUpAsync());
        await ProblemAssert.IsAsync(await stranger.GetAsync($"/api/v1/disputes/{disputeId}"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ProblemAssert.IsAsync(await stranger.GetAsync("/api/v1/admin/disputes"), HttpStatusCode.Forbidden, "FORBIDDEN");

        // The administrator lists, takes, then decides.
        var admin = await AdminAsync();
        var list = await OkAsync(await admin.GetAsync("/api/v1/admin/disputes?status=Ouvert"));
        var row = Assert.Single(list.GetProperty("items").EnumerateArray());
        Assert.Equal("Awa Cliente", row.GetProperty("clientName").GetString());
        await ProblemAssert.IsAsync(await admin.PostAsJsonAsync($"/api/v1/admin/disputes/{disputeId}/decide", new { decision = "ClasseSansSuite", reason = "x" }),
            HttpStatusCode.Conflict, "DISPUTE_NOT_IN_PROGRESS");
        var taken = await OkAsync(await admin.PostAsync($"/api/v1/admin/disputes/{disputeId}/take", null));
        Assert.True(taken.GetProperty("handledByMe").GetBoolean());
        Assert.Equal(2, taken.GetProperty("evidence").GetArrayLength());
        await ProblemAssert.IsAsync(await admin.PostAsync($"/api/v1/admin/disputes/{disputeId}/take", null), HttpStatusCode.Conflict, "DISPUTE_ALREADY_TAKEN");
        // The administrator reads the client's piece.
        var link = taken.GetProperty("evidence")[0].GetProperty("fileUrl").GetString();
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(link)).StatusCode);

        var decided = await OkAsync(await admin.PostAsJsonAsync($"/api/v1/admin/disputes/{disputeId}/decide",
            new { decision = "RevocationPrestation", reason = "La réparation n'a pas tenu." }));
        Assert.Equal("Resolu", decided.GetProperty("status").GetString());
        Assert.Equal("Revoquee", (await PrestationAsync(Client, id)).GetProperty("status").GetString());
        Assert.True(await NotifiedAsync(Client, "LitigeDecide"));
        await ProblemAssert.IsAsync(await Client.PostAsJsonAsync($"/api/v1/disputes/{disputeId}/evidence", new { link = "https://exemple.cg/x" }), HttpStatusCode.Conflict, "DISPUTE_CLOSED");

        await using var db = _api.NewContext();
        Assert.True(await db.Set<ServNova.Modules.Notifications.Domain.ActionLogEntry>().AnyAsync(a => a.Action == "disputes.decide" && a.ObjectId == disputeId));
    }

    [Fact]
    public async Task During_the_execution_either_party_contests_and_a_suspension_validates_and_suspends_the_other()
    {
        await PartiesAsync();
        var order = await OkAsync(await KeyedAsync(Client, $"/api/v1/offers/{_offer}/orders",
            new { address = "12 rue Mbochi", locationId = _brazzaville, plannedPaymentMode = "Especes", details = "Fuite." }), HttpStatusCode.Created);
        var id = (await OkAsync(await Provider.PostAsJsonAsync($"/api/v1/orders/{order.GetProperty("id")}/accept", new
        {
            price = new { amount = 15000, currency = "XAF" }, startDate = _api.Clock.GetUtcNow().AddHours(1), description = "Remplacement du joint.",
        }), HttpStatusCode.Created)).GetProperty("id").GetString()!;
        // Not before the start.
        await ProblemAssert.IsAsync(await KeyedAsync(Provider, $"/api/v1/prestations/{id}/disputes", new { reason = "Autre", description = "x" }), HttpStatusCode.Conflict, "INVALID_TRANSITION");
        await OkAsync(await Client.PostAsync($"/api/v1/prestations/{id}/conditions/accept", null));
        await LaterAsync(TimeSpan.FromHours(2));
        await OkAsync(await Provider.PostAsync($"/api/v1/prestations/{id}/start", null));

        var dispute = await OkAsync(await KeyedAsync(Provider, $"/api/v1/prestations/{id}/disputes",
            new { reason = "Autre", description = "Le client refuse l'accès au compteur." }), HttpStatusCode.Created);
        Assert.Equal("provider", dispute.GetProperty("openedBy").GetString());
        var disputeId = dispute.GetProperty("id").GetString();
        await ProblemAssert.IsAsync(await Client.PostAsJsonAsync($"/api/v1/prestations/{id}/revoke", new { reason = "x" }), HttpStatusCode.Conflict, "DISPUTE_ALREADY_OPEN");

        var admin = await AdminAsync();
        await OkAsync(await admin.PostAsync($"/api/v1/admin/disputes/{disputeId}/take", null));
        await ProblemAssert.HasFieldErrorAsync(await admin.PostAsJsonAsync($"/api/v1/admin/disputes/{disputeId}/decide", new { decision = "Suspension" }), "reason", "REQUIRED");
        await OkAsync(await admin.PostAsJsonAsync($"/api/v1/admin/disputes/{disputeId}/decide", new { decision = "Suspension", reason = "Comportement abusif." }));
        Assert.Equal("Validee", (await PrestationAsync(Provider, id)).GetProperty("status").GetString());

        await using var db = _api.NewContext();
        var client = await db.Users.SingleAsync(u => u.Id == _client.UserId);
        Assert.Equal(ServNova.Modules.Accounts.Domain.AccountStatus.Suspendu, client.Status);
    }
}
