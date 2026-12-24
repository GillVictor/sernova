using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ServNova.Integration.Tests.Api;

/// <summary>D89: the conversation of a prestation (EP-129 to EP-131), its privacy and its value as evidence.</summary>
public sealed class MessageTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Plumbing = "Travaux/Plomberie";
    private ApiHost _api = null!;
    private HttpClient _provider = null!;
    private HttpClient _client = null!;
    private string _prestation = null!;

    private string Url => $"/api/v1/prestations/{_prestation}/messages";

    public async Task InitializeAsync()
    {
        _api = await ApiHost.StartAsync(postgres);
        _provider = _api.Authorized(await _api.ProviderAsync(Plumbing));
        _client = _api.Authorized(await _api.SignUpAsync(displayName: "Awa Cliente"));
        var offer = (await OkAsync(await _provider.PostAsJsonAsync("/api/v1/offers", new
        {
            categoryId = await _api.CategoryAsync(Plumbing), title = "Réparation de fuite", description = "Intervention rapide.",
            type = "Service", modality = "ADomicile", pricingMode = "Fixe", price = new { amount = 15000, currency = "XAF" },
        }), HttpStatusCode.Created)).GetProperty("id").GetString();
        await OkAsync(await _provider.PostAsync($"/api/v1/offers/{offer}/publish", null));
        var order = await OkAsync(await KeyedAsync(_client, $"/api/v1/offers/{offer}/orders",
            new { address = "12 rue Mbochi", locationId = await _api.CityAsync("Brazzaville"), plannedPaymentMode = "Especes" }), HttpStatusCode.Created);
        _prestation = (await OkAsync(await _provider.PostAsJsonAsync($"/api/v1/orders/{order.GetProperty("id")}/accept",
            new { price = new { amount = 15000, currency = "XAF" }, description = "Remplacement du joint." }), HttpStatusCode.Created)).GetProperty("id").GetString()!;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonElement.Parse(body);
    }

    private static Task<HttpResponseMessage> KeyedAsync(HttpClient http, string url, object body, string? key = null)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        message.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return http.SendAsync(message);
    }

    private async Task<JsonElement> SayAsync(HttpClient who, string text)
    {
        _api.Clock.Advance(TimeSpan.FromSeconds(4)); // messages are ordered by their time
        return await OkAsync(await KeyedAsync(who, Url, new { text }), HttpStatusCode.Created);
    }

    private static async Task<int> MessageNotificationsAsync(HttpClient who) =>
        (await OkAsync(await who.GetAsync("/api/v1/notifications"))).GetProperty("items").EnumerateArray().Count(n => n.GetProperty("type").GetString() == "NouveauMessage");

    private async Task<JsonElement> ContestAsync()
    {
        await OkAsync(await _client.PostAsync($"/api/v1/prestations/{_prestation}/conditions/accept", null));
        await OkAsync(await _provider.PostAsync($"/api/v1/prestations/{_prestation}/start", null));
        return await OkAsync(await KeyedAsync(_client, $"/api/v1/prestations/{_prestation}/disputes",
            new { reason = "NonConforme", description = "La fuite continue." }), HttpStatusCode.Created);
    }

    [Fact]
    public async Task The_parties_write_to_each_other_and_see_what_is_unread()
    {
        var sent = await SayAsync(_client, "  Bonjour, le portail est vert.  ");
        Assert.Equal("Bonjour, le portail est vert.", sent.GetProperty("text").GetString());
        Assert.Equal("client", sent.GetProperty("author").GetString());
        Assert.True(sent.GetProperty("mine").GetBoolean());
        await SayAsync(_client, "Sonnez deux fois.");
        // One notification for the two unread messages, and it does not repeat their text.
        Assert.Equal(1, await MessageNotificationsAsync(_provider));

        var seen = await OkAsync(await _provider.GetAsync(Url));
        Assert.Equal("provider", seen.GetProperty("role").GetString());
        Assert.Equal("Awa Cliente", seen.GetProperty("counterpartName").GetString());
        Assert.True(seen.GetProperty("canWrite").GetBoolean());
        Assert.Equal(2, seen.GetProperty("unreadCount").GetInt32());
        var newest = seen.GetProperty("messages")[0];
        Assert.Equal("Sonnez deux fois.", newest.GetProperty("text").GetString());
        Assert.False(newest.GetProperty("mine").GetBoolean());
        var row = (await OkAsync(await _provider.GetAsync("/api/v1/prestations?role=provider"))).GetProperty("items")[0];
        Assert.Equal(2, row.GetProperty("unreadMessages").GetInt32());

        await OkAsync(await _provider.PostAsync($"{Url}/read", null), HttpStatusCode.NoContent);
        Assert.Equal(0, (await OkAsync(await _provider.GetAsync($"/api/v1/prestations/{_prestation}"))).GetProperty("unreadMessages").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, (await OkAsync(await _client.GetAsync(Url))).GetProperty("messages")[0].GetProperty("readAt").ValueKind);

        await SayAsync(_client, "Merci !");
        Assert.Equal(2, await MessageNotificationsAsync(_provider));
        await SayAsync(_provider, "J'arrive à 10 h.");
        Assert.Equal(1, await MessageNotificationsAsync(_client));
    }

    [Fact]
    public async Task The_conversation_is_read_page_by_page_and_a_resent_message_is_not_doubled()
    {
        for (var i = 1; i <= 5; i++)
            await SayAsync(_client, $"Message {i}");
        var first = await OkAsync(await _provider.GetAsync($"{Url}?limit=3"));
        Assert.Equal(["Message 5", "Message 4", "Message 3"], first.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("text").GetString()));
        var second = await OkAsync(await _provider.GetAsync($"{Url}?limit=3&cursor={Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!)}"));
        Assert.Equal(["Message 2", "Message 1"], second.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("text").GetString()));
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextCursor").ValueKind);
        await ProblemAssert.HasFieldErrorAsync(await _provider.GetAsync($"{Url}?cursor=abc"), "cursor", "INVALID");

        var key = Guid.NewGuid().ToString();
        var once = await OkAsync(await KeyedAsync(_provider, Url, new { text = "Reçu" }, key), HttpStatusCode.Created);
        var again = await OkAsync(await KeyedAsync(_provider, Url, new { text = "Reçu" }, key), HttpStatusCode.Created);
        Assert.Equal(once.GetProperty("id").GetString(), again.GetProperty("id").GetString());
        Assert.Equal(6, (await OkAsync(await _client.GetAsync(Url))).GetProperty("messages").GetArrayLength());
    }

    [Fact]
    public async Task A_stranger_a_guest_and_bad_input_are_refused()
    {
        await SayAsync(_client, "Privé");
        var stranger = await _api.SignUpAsync(displayName: "Curieux");
        await _api.GrantAsync(stranger, "disputes.resolve", "prestations.supervise"); // not contested: private, even for them
        var http = _api.Authorized(stranger);
        await ProblemAssert.IsAsync(await http.GetAsync(Url), HttpStatusCode.NotFound, "NOT_FOUND");
        await ProblemAssert.IsAsync(await KeyedAsync(http, Url, new { text = "Coucou" }), HttpStatusCode.NotFound, "NOT_FOUND");
        await ProblemAssert.IsAsync(await http.PostAsync($"{Url}/read", null), HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient().GetAsync(Url)).StatusCode);

        await ProblemAssert.HasFieldErrorAsync(await KeyedAsync(_client, Url, new { text = " " }), "text", "REQUIRED");
        await ProblemAssert.HasFieldErrorAsync(await KeyedAsync(_client, Url, new { text = new string('a', 1001) }), "text", "TOO_LONG");
    }

    [Fact]
    public async Task An_author_sends_twenty_messages_a_minute_at_most()
    {
        for (var i = 0; i < 20; i++)
            await OkAsync(await KeyedAsync(_client, Url, new { text = $"{i}" }), HttpStatusCode.Created);
        var refused = await KeyedAsync(_client, Url, new { text = "De trop" });
        await ProblemAssert.IsAsync(refused, HttpStatusCode.TooManyRequests, "RATE_LIMITED");
        await OkAsync(await KeyedAsync(_provider, Url, new { text = "Moi, je peux" }), HttpStatusCode.Created);
        _api.Clock.Advance(TimeSpan.FromSeconds(61));
        await OkAsync(await KeyedAsync(_client, Url, new { text = "Je reprends" }), HttpStatusCode.Created);
    }

    [Fact]
    public async Task Once_contested_the_conversation_is_closed_and_the_administrator_reads_it_on_the_record()
    {
        await SayAsync(_client, "Le joint fuit encore.");
        await ContestAsync();
        await ProblemAssert.IsAsync(await KeyedAsync(_provider, Url, new { text = "Attendez" }), HttpStatusCode.Conflict, "CONVERSATION_CLOSED");
        Assert.False((await OkAsync(await _client.GetAsync(Url))).GetProperty("canWrite").GetBoolean());

        var supervisor = await _api.SignUpAsync(displayName: "Superviseur");
        await _api.GrantAsync(supervisor, "prestations.supervise");
        await ProblemAssert.IsAsync(await _api.Authorized(supervisor).GetAsync(Url), HttpStatusCode.NotFound, "NOT_FOUND");

        var admin = await _api.SignUpAsync(displayName: "Admin Litiges");
        await _api.GrantAsync(admin, "disputes.resolve");
        var read = await OkAsync(await _api.Authorized(admin).GetAsync(Url));
        Assert.Equal("admin", read.GetProperty("role").GetString());
        Assert.False(read.GetProperty("canWrite").GetBoolean());
        Assert.Equal("client", read.GetProperty("messages")[0].GetProperty("author").GetString());
        await using var db = _api.NewContext();
        Assert.Equal(1, await db.Set<ServNova.Modules.Notifications.Domain.ActionLogEntry>().CountAsync(a => a.Action == "messages.read" && a.ActorId == admin.UserId));
    }

    [Fact]
    public async Task The_database_refuses_to_change_or_remove_a_message()
    {
        await SayAsync(_client, "Preuve");
        await using var db = _api.NewContext();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE transactions.messages SET text = 'Faux'"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM transactions.messages"));
        await OkAsync(await _provider.PostAsync($"{Url}/read", null), HttpStatusCode.NoContent);
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE transactions.messages SET read_at = NULL"));
    }
}
