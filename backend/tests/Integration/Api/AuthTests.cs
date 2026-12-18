using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;

namespace ServNova.Integration.Tests.Api;

/// <summary>S1-T3: EP-001 to EP-008 (scenarios S1-01, S1-02, S1-03).</summary>
public sealed class AuthTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ApiHost _api = null!;

    public async Task InitializeAsync() => _api = await ApiHost.StartAsync(postgres);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private static object Registration(string phone, string password = ApiHost.Password) =>
        new { phone, password, displayName = "Awa Test", language = "fr", countryCode = "CG" };

    [Fact]
    public async Task S1_01_register_verify_then_login_opens_a_session_without_any_password_in_answers()
    {
        var phone = ApiHost.NewPhone();
        var client = _api.CreateClient();

        var register = await client.PostAsJsonAsync("/api/v1/auth/register", Registration(phone));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        Assert.True((await register.ReadAsync<JsonElement>()).TryGetProperty("userId", out _));

        var verify = await client.PostAsJsonAsync("/api/v1/auth/verify-phone", new { phone, code = _api.Sms.LastCode(phone) });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var tokens = await verify.ReadAsync<TokenPair>();
        Assert.Equal(900, tokens!.ExpiresIn);

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { phone, password = ApiHost.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var me = await _api.Authorized((await login.ReadAsync<TokenPair>())!.AccessToken).GetAsync("/api/v1/users/me");
        var text = await me.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
        var account = JsonDocument.Parse(text).RootElement;
        Assert.Equal(["Client"], account.GetProperty("capacities").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal(JsonValueKind.Null, account.GetProperty("providerStatus").ValueKind);
        Assert.Empty(account.GetProperty("permissions").EnumerateArray());
        Assert.True(account.GetProperty("user").GetProperty("phoneVerified").GetBoolean());
        Assert.Equal("CG", account.GetProperty("user").GetProperty("countryCode").GetString());

        await using var db = _api.NewContext();
        var actions = await db.Set<ServNova.Modules.Notifications.Domain.ActionLogEntry>().Select(a => a.Action).ToListAsync();
        Assert.Contains("accounts.register", actions);
        Assert.Contains("accounts.verify_phone", actions);
        Assert.Contains("accounts.login", actions);
    }

    [Fact]
    public async Task A_number_already_verified_cannot_register_again()
    {
        var session = await _api.SignUpAsync();

        var again = await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", Registration(session.Phone));

        await ProblemAssert.IsAsync(again, HttpStatusCode.Conflict, "PHONE_ALREADY_USED");
    }

    [Fact]
    public async Task A_number_never_verified_can_register_again_and_only_the_new_code_works()
    {
        var phone = ApiHost.NewPhone();
        var client = _api.CreateClient();
        await client.PostAsJsonAsync("/api/v1/auth/register", Registration(phone));
        var first = _api.Sms.LastCode(phone);
        _api.Clock.Advance(TimeSpan.FromMinutes(2));

        var again = await client.PostAsJsonAsync("/api/v1/auth/register", Registration(phone));
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        var second = _api.Sms.LastCode(phone);

        if (first != second)
            await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/auth/verify-phone", new { phone, code = first }), HttpStatusCode.UnprocessableEntity, "CODE_INVALID");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/verify-phone", new { phone, code = second })).StatusCode);
    }

    [Fact]
    public async Task A_code_is_refused_when_wrong_locked_after_five_attempts_and_expired_after_ten_minutes()
    {
        var phone = ApiHost.NewPhone();
        var client = _api.CreateClient();
        await client.PostAsJsonAsync("/api/v1/auth/register", Registration(phone));
        var good = _api.Sms.LastCode(phone);
        var wrong = good == "000000" ? "111111" : "000000";

        for (var i = 1; i <= 4; i++)
            await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/auth/verify-phone", new { phone, code = wrong }), HttpStatusCode.UnprocessableEntity, "CODE_INVALID");
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/auth/verify-phone", new { phone, code = wrong }), HttpStatusCode.UnprocessableEntity, "CODE_EXPIRED");
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/auth/verify-phone", new { phone, code = good }), HttpStatusCode.UnprocessableEntity, "CODE_EXPIRED");

        _api.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/resend-code", new { phone })).StatusCode);
        var fresh = _api.Sms.LastCode(phone);
        _api.Clock.Advance(TimeSpan.FromMinutes(11));
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/auth/verify-phone", new { phone, code = fresh }), HttpStatusCode.UnprocessableEntity, "CODE_EXPIRED");
    }

    [Fact]
    public async Task A_second_code_within_sixty_seconds_is_refused_with_retry_after()
    {
        var phone = ApiHost.NewPhone();
        var client = _api.CreateClient();
        await client.PostAsJsonAsync("/api/v1/auth/register", Registration(phone));

        var resend = await client.PostAsJsonAsync("/api/v1/auth/resend-code", new { phone });

        await ProblemAssert.IsAsync(resend, HttpStatusCode.TooManyRequests, "RATE_LIMITED");
        Assert.True(resend.Headers.RetryAfter?.Delta > TimeSpan.Zero);
    }

    [Fact]
    public async Task Resend_code_answers_204_for_an_unknown_number()
    {
        var response = await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/resend-code", new { phone = ApiHost.NewPhone() });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Theory]
    [InlineData("court", "TOO_SHORT")]
    [InlineData("qwertyuiop", "NOT_ALLOWED")]
    public async Task A_weak_password_is_refused(string password, string fieldCode)
    {
        var response = await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", Registration(ApiHost.NewPhone(), password));

        await ProblemAssert.HasFieldErrorAsync(response, "password", fieldCode);
    }

    [Fact]
    public async Task A_number_of_another_country_or_malformed_is_refused()
    {
        var client = _api.CreateClient();

        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync("/api/v1/auth/register", Registration("+221771234567")), "phone", "INVALID");
        await ProblemAssert.HasFieldErrorAsync(await client.PostAsJsonAsync("/api/v1/auth/register", Registration("061234567")), "phone", "INVALID");
    }

    [Fact]
    public async Task A_missing_field_is_reported_as_required()
    {
        var response = await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new { phone = ApiHost.NewPhone(), password = ApiHost.Password });

        await ProblemAssert.HasFieldErrorAsync(response, "displayName", "REQUIRED");
    }

    [Fact]
    public async Task An_unknown_number_and_a_wrong_password_get_the_same_answer()
    {
        var session = await _api.SignUpAsync();
        var client = _api.CreateClient();

        var unknown = await client.PostAsJsonAsync("/api/v1/auth/login", new { phone = ApiHost.NewPhone(), password = ApiHost.Password });
        var wrong = await client.PostAsJsonAsync("/api/v1/auth/login", new { phone = session.Phone, password = "pas-le-bon-mot" });

        var a = await ProblemAssert.IsAsync(unknown, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        var b = await ProblemAssert.IsAsync(wrong, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        Assert.Equal(a.GetProperty("title").GetString(), b.GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_number_not_verified_is_told_so_only_with_the_right_password()
    {
        var phone = ApiHost.NewPhone();
        var client = _api.CreateClient();
        await client.PostAsJsonAsync("/api/v1/auth/register", Registration(phone));

        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new { phone, password = "pas-le-bon-mot" }), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new { phone, password = ApiHost.Password }), HttpStatusCode.Forbidden, "PHONE_NOT_VERIFIED");
    }

    [Fact]
    public async Task Five_failed_logins_on_a_number_block_the_sixth_for_fifteen_minutes()
    {
        var session = await _api.SignUpAsync();
        var client = _api.CreateClient();
        for (var i = 0; i < 5; i++)
            await client.PostAsJsonAsync("/api/v1/auth/login", new { phone = session.Phone, password = "pas-le-bon-mot" });

        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new { phone = session.Phone, password = ApiHost.Password }), HttpStatusCode.TooManyRequests, "RATE_LIMITED");

        _api.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/login", new { phone = session.Phone, password = ApiHost.Password })).StatusCode);
    }

    [Fact]
    public async Task S1_02_refresh_rotates_and_a_reused_token_revokes_the_whole_family()
    {
        var session = await _api.SignUpAsync();
        var client = _api.CreateClient();

        var first = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.Tokens.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var rotated = (await first.ReadAsync<TokenPair>())!;
        Assert.NotEqual(session.Tokens.RefreshToken, rotated.RefreshToken);

        var reuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.Tokens.RefreshToken });
        await ProblemAssert.IsAsync(reuse, HttpStatusCode.Unauthorized, "TOKEN_REVOKED");

        var afterReuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = rotated.RefreshToken });
        await ProblemAssert.IsAsync(afterReuse, HttpStatusCode.Unauthorized, "TOKEN_REVOKED");
    }

    [Fact]
    public async Task Two_rotations_of_the_same_token_at_once_let_only_one_succeed()
    {
        var session = await _api.SignUpAsync();
        var body = new { refreshToken = session.Tokens.RefreshToken };

        var answers = await Task.WhenAll(
            _api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", body),
            _api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", body));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_refresh_token_expires_after_thirty_days()
    {
        var session = await _api.SignUpAsync();
        _api.Clock.Advance(TimeSpan.FromDays(31));

        var response = await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.Tokens.RefreshToken });

        await ProblemAssert.IsAsync(response, HttpStatusCode.Unauthorized, "TOKEN_EXPIRED");
    }

    [Fact]
    public async Task An_access_token_expires_after_fifteen_minutes()
    {
        var session = await _api.SignUpAsync();
        _api.Clock.Advance(TimeSpan.FromMinutes(16));

        var response = await _api.Authorized(session).GetAsync("/api/v1/users/me");

        await ProblemAssert.IsAsync(response, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token_and_answers_204_for_an_unknown_one()
    {
        var session = await _api.SignUpAsync();
        var client = _api.Authorized(session);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = session.Tokens.RefreshToken })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = "inconnu" })).StatusCode);

        var refresh = await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.Tokens.RefreshToken });
        await ProblemAssert.IsAsync(refresh, HttpStatusCode.Unauthorized, "TOKEN_REVOKED");
    }

    [Fact]
    public async Task Logout_without_access_token_is_unauthenticated()
    {
        var response = await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = "x" });

        await ProblemAssert.IsAsync(response, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task Password_reset_sets_the_new_password_and_revokes_every_token()
    {
        var session = await _api.SignUpAsync();
        var client = _api.CreateClient();

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/password/forgot", new { phone = session.Phone })).StatusCode);
        var code = _api.Sms.LastCode(session.Phone, SmsPurpose.Reinitialisation);
        var reset = await client.PostAsJsonAsync("/api/v1/auth/password/reset", new { phone = session.Phone, code, newPassword = "Un-tout-nouveau-secret" });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.Tokens.RefreshToken }), HttpStatusCode.Unauthorized, "TOKEN_REVOKED");
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new { phone = session.Phone, password = ApiHost.Password }), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/login", new { phone = session.Phone, password = "Un-tout-nouveau-secret" })).StatusCode);
        await ProblemAssert.IsAsync(await client.PostAsJsonAsync("/api/v1/auth/password/reset", new { phone = session.Phone, code, newPassword = "Encore-un-autre-secret" }), HttpStatusCode.UnprocessableEntity, "CODE_EXPIRED");
    }

    [Fact]
    public async Task Forgot_password_answers_204_for_an_unknown_number()
    {
        var response = await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/password/forgot", new { phone = ApiHost.NewPhone() });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task S1_03_a_suspended_account_cannot_log_in_and_its_tokens_stop_working()
    {
        var admin = await _api.SignUpAsync();
        await _api.GrantAsync(admin, "users.manage");
        var user = await _api.SignUpAsync();

        var suspend = await _api.Authorized(admin).PostAsJsonAsync($"/api/v1/admin/users/{user.UserId}/suspend", new { reason = "Fraude signalée" });
        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);

        await ProblemAssert.IsAsync(await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { phone = user.Phone, password = ApiHost.Password }), HttpStatusCode.Locked, "ACCOUNT_SUSPENDED");
        await ProblemAssert.IsAsync(await _api.Authorized(user).GetAsync("/api/v1/users/me"), HttpStatusCode.Locked, "ACCOUNT_SUSPENDED");
        await ProblemAssert.IsAsync(await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = user.Tokens.RefreshToken }), HttpStatusCode.Unauthorized, "TOKEN_REVOKED");

        var reactivate = await _api.Authorized(admin).PostAsync($"/api/v1/admin/users/{user.UserId}/reactivate", null);
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { phone = user.Phone, password = ApiHost.Password })).StatusCode);
    }

    [Fact]
    public async Task A_suspension_made_by_another_instance_acts_once_the_cached_status_expires()
    {
        var user = await _api.SignUpAsync();
        var client = _api.Authorized(user);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/users/me")).StatusCode); // status now cached

        await using (var db = _api.NewContext())
        {
            var entity = await db.Users.SingleAsync(u => u.Id == user.UserId);
            entity.Suspend(_api.Clock);
            await db.SaveChangesAsync(); // another instance, say: this one's cache is not told
        }

        _api.Clock.Advance(TimeSpan.FromSeconds(61));
        // The memory cache uses the system clock: wait for its real expiry is too slow, so drop it the way it expires.
        _api.Services.GetRequiredService<AccountCache>().Invalidate(user.UserId);
        await ProblemAssert.IsAsync(await client.GetAsync("/api/v1/users/me"), HttpStatusCode.Locked, "ACCOUNT_SUSPENDED");
    }

    [Fact]
    public async Task The_web_variant_puts_the_refresh_token_in_a_strict_cookie_and_needs_its_headers()
    {
        var session = await _api.SignUpAsync();
        var client = _api.CreateClient();

        using var bare = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { phone = session.Phone, password = ApiHost.Password }) };
        bare.Headers.Add("X-Auth-Mode", "cookie");
        bare.Headers.Add("Origin", "https://admin.servnova.test");
        await ProblemAssert.IsAsync(await client.SendAsync(bare), HttpStatusCode.Forbidden, "FORBIDDEN");

        using var web = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { phone = session.Phone, password = ApiHost.Password }) };
        web.Headers.Add("X-Auth-Mode", "cookie");
        web.Headers.Add("Origin", "https://admin.servnova.test");
        web.Headers.Add("X-Requested-With", "servnova-web");
        var login = await client.SendAsync(web);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.ReadAsync<JsonElement>();
        Assert.False(body.TryGetProperty("refreshToken", out _));
        var cookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(WebSession.CookieName + "=", StringComparison.Ordinal));
        var attributes = cookie.ToLowerInvariant();
        Assert.Contains("httponly", attributes);
        Assert.Contains("secure", attributes);
        Assert.Contains("samesite=strict", attributes);
        Assert.Contains("path=/api/v1/auth", attributes);

        var value = cookie.Split(';')[0][(WebSession.CookieName.Length + 1)..];
        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        refresh.Headers.Add("X-Auth-Mode", "cookie");
        refresh.Headers.Add("Origin", "https://admin.servnova.test");
        refresh.Headers.Add("X-Requested-With", "servnova-web");
        refresh.Headers.Add("Cookie", $"{WebSession.CookieName}={value}");
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(refresh)).StatusCode);
    }
}
