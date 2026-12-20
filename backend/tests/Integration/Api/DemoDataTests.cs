using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServNova.Api.Startup;
using ServNova.Modules.Accounts.Infrastructure;

namespace ServNova.Integration.Tests.Api;

/// <summary>Demonstration data of the development profile (D74): replayable, and every account can sign in.</summary>
public sealed class DemoDataTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private async Task SeedAsync()
    {
        await using var scope = _api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();
    }

    private async Task<HttpClient> SignInAsync(DemoAccount account)
    {
        var login = await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { phone = account.Phone, password = account.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return _api.Authorized((await login.Content.ReadFromJsonAsync<TokenPair>(ApiHost.Json))!.AccessToken);
    }

    [Fact]
    public async Task Demo_accounts_sign_in_and_the_offers_are_published()
    {
        await SeedAsync();
        await SeedAsync(); // replayable: nothing is duplicated

        await using (var db = _api.NewContext())
        {
            foreach (var account in DemoDataSeeder.Accounts)
                Assert.Single(await db.Users.Where(u => u.Phone == account.Phone && u.PhoneVerified).ToListAsync());
            Assert.Equal(3, await db.Offers.CountAsync());
            Assert.Equal(3, await db.OfferItems.CountAsync());
            Assert.Equal(10, await db.Slots.CountAsync());
            Assert.Single(await db.Requests.ToListAsync());
        }

        var search = await (await _api.CreateClient().GetAsync("/api/v1/offers?q=fuite")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Single(search.GetProperty("items").EnumerateArray());

        var provider = await SignInAsync(DemoDataSeeder.Provider);
        var profile = await (await provider.GetAsync("/api/v1/providers/me")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("MTN", profile.GetProperty("mobileMoneyOperator").GetString());
        // Voie B: the demo client's request is in the demo provider's feed.
        var feed = await (await provider.GetAsync("/api/v1/requests/feed")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Chauffe-eau qui ne chauffe plus", Assert.Single(feed.GetProperty("items").EnumerateArray()).GetProperty("request").GetProperty("title").GetString());

        var admin = await SignInAsync(DemoDataSeeder.Admin);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/admin/offers")).StatusCode);

        var client = await SignInAsync(DemoDataSeeder.Client);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/offers")).StatusCode);

        // Lot 7: the demo courier is active and has nothing to deliver yet.
        var courier = await SignInAsync(DemoDataSeeder.Courier);
        var available = await (await courier.GetAsync("/api/v1/deliveries/available")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Empty(available.GetProperty("items").EnumerateArray());
    }
}
