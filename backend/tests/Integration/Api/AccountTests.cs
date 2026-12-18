using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ServNova.Integration.Tests.Api;

/// <summary>S1-T4: EP-009, EP-010, EP-012, EP-013, EP-125.</summary>
public sealed class AccountTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task Reading_the_account_needs_a_token()
    {
        await ProblemAssert.IsAsync(await _api.CreateClient().GetAsync("/api/v1/users/me"), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task Patch_changes_only_the_fields_sent_and_logs_their_names_only()
    {
        var session = await _api.SignUpAsync();
        var client = _api.Authorized(session);

        var response = await client.PatchAsJsonAsync("/api/v1/users/me", new { displayName = "  Awa Nouvelle  ", email = "awa@exemple.cg" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await response.ReadAsync<JsonElement>();
        Assert.Equal("Awa Nouvelle", user.GetProperty("displayName").GetString());
        Assert.Equal("awa@exemple.cg", user.GetProperty("email").GetString());
        Assert.False(user.GetProperty("emailVerified").GetBoolean());
        Assert.Equal("fr", user.GetProperty("language").GetString());

        await using var db = _api.NewContext();
        var details = await db.Set<ServNova.Modules.Notifications.Domain.ActionLogEntry>()
            .Where(a => a.Action == "accounts.update_profile" && a.ObjectId == session.UserId.ToString()).Select(a => a.Details).SingleAsync();
        Assert.Contains("displayName", details);
        Assert.DoesNotContain("awa@exemple.cg", details);
    }

    [Fact]
    public async Task An_email_used_by_another_account_is_refused_whatever_its_case_and_null_clears_it()
    {
        var first = await _api.SignUpAsync();
        var second = await _api.SignUpAsync();
        await _api.Authorized(first).PatchAsJsonAsync("/api/v1/users/me", new { email = "Moussa@Exemple.cg" });

        await ProblemAssert.IsAsync(await _api.Authorized(second).PatchAsJsonAsync("/api/v1/users/me", new { email = "moussa@exemple.CG" }), HttpStatusCode.Conflict, "EMAIL_ALREADY_USED");
        Assert.Equal(HttpStatusCode.OK, (await _api.Authorized(first).PatchAsJsonAsync("/api/v1/users/me", new { email = "moussa@exemple.cg" })).StatusCode);

        var cleared = await _api.Authorized(first).PatchAsync("/api/v1/users/me", JsonContent.Create(new Dictionary<string, object?> { ["email"] = null }));
        Assert.Equal(JsonValueKind.Null, (await cleared.ReadAsync<JsonElement>()).GetProperty("email").ValueKind);
    }

    [Fact]
    public async Task An_empty_patch_or_a_null_display_name_is_refused()
    {
        var client = _api.Authorized(await _api.SignUpAsync());

        await ProblemAssert.HasFieldErrorAsync(await client.PatchAsJsonAsync("/api/v1/users/me", new { }), "body", "REQUIRED");
        await ProblemAssert.HasFieldErrorAsync(
            await client.PatchAsync("/api/v1/users/me", JsonContent.Create(new Dictionary<string, object?> { ["displayName"] = null })), "displayName", "REQUIRED");
        await ProblemAssert.HasFieldErrorAsync(await client.PatchAsJsonAsync("/api/v1/users/me", new { language = "en" }), "language", "INVALID");
    }

    [Fact]
    public async Task A_device_token_moves_to_its_new_owner_and_an_eleventh_device_drops_the_oldest()
    {
        var first = await _api.SignUpAsync();
        var second = await _api.SignUpAsync();
        var client = _api.Authorized(first);
        for (var i = 0; i < 11; i++)
        {
            _api.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/v1/users/me/devices", new { fcmToken = $"token-{first.UserId}-{i}", platform = "Android" })).StatusCode);
        }

        await using (var db = _api.NewContext())
        {
            var tokens = await db.DeviceTokens.Where(d => d.UserId == first.UserId).Select(d => d.FcmToken).ToListAsync();
            Assert.Equal(10, tokens.Count);
            Assert.DoesNotContain($"token-{first.UserId}-0", tokens);
        }

        await _api.Authorized(second).PutAsJsonAsync("/api/v1/users/me/devices", new { fcmToken = $"token-{first.UserId}-5", platform = "iOS" });
        await using (var db = _api.NewContext())
            Assert.Equal(second.UserId, (await db.DeviceTokens.SingleAsync(d => d.FcmToken == $"token-{first.UserId}-5")).UserId);
    }

    [Fact]
    public async Task Removing_a_device_answers_204_and_never_touches_another_account()
    {
        var first = await _api.SignUpAsync();
        var second = await _api.SignUpAsync();
        await _api.Authorized(first).PutAsJsonAsync("/api/v1/users/me/devices", new { fcmToken = "appareil-de-first", platform = "Web" });

        Assert.Equal(HttpStatusCode.NoContent, (await _api.Authorized(second).DeleteAsync("/api/v1/users/me/devices/appareil-de-first")).StatusCode);
        await using (var db = _api.NewContext())
            Assert.True(await db.DeviceTokens.AnyAsync(d => d.FcmToken == "appareil-de-first"));

        Assert.Equal(HttpStatusCode.NoContent, (await _api.Authorized(first).DeleteAsync("/api/v1/users/me/devices/appareil-de-first")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Authorized(first).DeleteAsync("/api/v1/users/me/devices/appareil-de-first")).StatusCode);
    }

    [Fact]
    public async Task An_unknown_platform_is_refused()
    {
        var response = await _api.Authorized(await _api.SignUpAsync()).PutAsJsonAsync("/api/v1/users/me/devices", new { fcmToken = "x", platform = "Windows" });

        await ProblemAssert.IsAsync(response, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task The_preferred_payment_mode_is_saved()
    {
        var client = _api.Authorized(await _api.SignUpAsync());

        var response = await client.PatchAsJsonAsync("/api/v1/users/me/payment-preference", new { preferredPaymentMode = "MobileMoney" });

        Assert.Equal("MobileMoney", (await response.ReadAsync<JsonElement>()).GetProperty("preferredPaymentMode").GetString());
        await ProblemAssert.IsAsync(await client.PatchAsJsonAsync("/api/v1/users/me/payment-preference", new { preferredPaymentMode = "Cheque" }), HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED");
    }
}
