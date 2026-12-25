using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Persistence;
using ServNova.Persistence.Seed;

namespace ServNova.Integration.Tests.Api;

/// <summary>Keeps the SMS codes instead of sending them, so that a test can read them.</summary>
public sealed class CapturingSmsSender : ISmsSender
{
    private readonly ConcurrentDictionary<(string, SmsPurpose), string> _last = new();

    public Task SendCodeAsync(string phone, string code, SmsPurpose purpose, CancellationToken cancellationToken)
    {
        _last[(phone, purpose)] = code;
        return Task.CompletedTask;
    }

    public string LastCode(string phone, SmsPurpose purpose = SmsPurpose.Verification) => _last[(phone, purpose)];
}

/// <summary>The real API on a new, migrated and seeded PostgreSQL database, with a clock the test moves.</summary>
public sealed class ApiHost : WebApplicationFactory<Program>
{
    private readonly string _connectionString;

    private ApiHost(string connectionString) => _connectionString = connectionString;

    public CapturingSmsSender Sms { get; } = new();

    public ManualTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));

    public static async Task<ApiHost> StartAsync(PostgresFixture postgres)
    {
        var connectionString = await postgres.NewMigratedDatabaseAsync();
        var host = new ApiHost(connectionString);
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ReferenceDataSeeder>().SeedAsync(allowUnverifiedCoordinates: true);
        return host;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        builder.UseSetting("Auth:PasswordIterations", "1000"); // fast tests; production keeps 210 000 (D46)
        builder.UseSetting("RateLimiting:Strict:PermitLimit", "1000");
        builder.UseSetting("Cors:AllowedOrigins:0", "https://admin.servnova.test");
        builder.UseSetting("Files:Root", FilesRoot);
        builder.UseSetting("Files:MaxBytes", "100000");
        builder.UseSetting("Payments:WebhookSecret", WebhookSecret);
        builder.UseSetting("ScheduledTasks:Enabled", "false"); // the tests run the tasks themselves (RunTasksAsync)
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(Sms);
        });
    }

    public const string WebhookSecret = "test-webhook-secret";

    public string FilesRoot { get; } = Path.Combine(Path.GetTempPath(), "servnova-tests", Guid.NewGuid().ToString("N"));

    public ServNovaDbContext NewContext() => PostgresFixture.ContextFor(_connectionString);

    private static int _phoneCounter = 1_000_000;

    /// <summary>A new Congolese number for each call (tests never share an account).</summary>
    public static string NewPhone() => "+24206" + Interlocked.Increment(ref _phoneCounter).ToString("D7", System.Globalization.CultureInfo.InvariantCulture);

    public static string NewCameroonPhone() => "+23769" + Interlocked.Increment(ref _phoneCounter).ToString("D7", System.Globalization.CultureInfo.InvariantCulture);

    public const string Password = "Un-mot-de-passe-solide";

    /// <summary>Registers and verifies an account; returns its tokens.</summary>
    public async Task<Session> SignUpAsync(string? phone = null, string displayName = "Awa Test", string countryCode = "CG")
    {
        phone ??= countryCode == "CM" ? NewCameroonPhone() : NewPhone();
        var client = CreateClient();
        var register = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { phone, password = Password, displayName, language = "fr", countryCode });
        register.EnsureSuccessStatusCode();
        var verify = await client.PostAsJsonAsync("/api/v1/auth/verify-phone", new { phone, code = Sms.LastCode(phone) });
        verify.EnsureSuccessStatusCode();
        var tokens = await verify.Content.ReadFromJsonAsync<TokenPair>(Json);
        var id = (await (await Authorized(tokens!.AccessToken).GetAsync("/api/v1/users/me")).Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("user").GetProperty("id").GetGuid();
        return new Session(id, phone, tokens);
    }

    public HttpClient Authorized(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    public HttpClient Authorized(Session session) => Authorized(session.Tokens.AccessToken);

    /// <summary>Signs in again (after <see cref="Clock"/> moved past the 15 min access token) and returns a client.</summary>
    public async Task<HttpClient> SignInAsync(Session session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var login = await CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { phone = session.Phone, password = Password });
        login.EnsureSuccessStatusCode();
        return Authorized((await login.Content.ReadFromJsonAsync<TokenPair>(Json))!.AccessToken);
    }

    /// <summary>Id of a seeded category, by its path ("Services à domicile/Couture et retouches").</summary>
    public async Task<Guid> CategoryAsync(string path)
    {
        await using var db = NewContext();
        Guid? parent = null;
        foreach (var name in path.Split('/'))
        {
            var key = name.ToLowerInvariant();
            parent = (await db.Categories.SingleAsync(c => c.ParentId == parent && c.NameKey == key)).Id;
        }

        return parent!.Value;
    }

    /// <summary>A location id of the seed (city level).</summary>
    public async Task<Guid> CityAsync(string city)
    {
        await using var db = NewContext();
        return (await db.Locations.SingleAsync(l => l.City == city && l.District == null)).Id;
    }

    /// <summary>A quarter of the seed (D92).</summary>
    public async Task<Guid> QuarterAsync(string city, string district)
    {
        await using var db = NewContext();
        return (await db.Locations.SingleAsync(l => l.City == city && l.District == district)).Id;
    }

    /// <summary>Signs up and activates the provider capacity with one service.</summary>
    public async Task<Session> ProviderAsync(string service = "Vente de biens/Vide-grenier")
    {
        var session = await SignUpAsync();
        var response = await Authorized(session).PostAsJsonAsync("/api/v1/users/me/provider", new
        {
            businessName = "Atelier Test",
            workLocationId = await CityAsync("Brazzaville"),
            coverageMode = "Ville",
            serviceIds = new[] { await CategoryAsync(service) },
        });
        response.EnsureSuccessStatusCode();
        return session;
    }

    /// <summary>Gives permissions directly in the database (the API offers no way to create an admin, D49).</summary>
    public async Task GrantAsync(Session session, params string[] codes)
    {
        await using var db = NewContext();
        foreach (var code in codes)
        {
            var permission = db.Permissions.Single(p => p.Code == code);
            db.UserPermissions.Add(new UserPermission(session.UserId, permission.Id));
        }

        await db.SaveChangesAsync();
        Services.GetRequiredService<AccountCache>().Invalidate(session.UserId); // the sign-up already cached "no permission"
    }

    /// <summary>Runs every scheduled task once, at the time of <see cref="Clock"/>.</summary>
    public Task RunTasksAsync() => Services.GetRequiredService<ServNova.Api.Startup.ScheduledTaskRunner>().RunOnceAsync(CancellationToken.None);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}

public sealed record Session(Guid UserId, string Phone, TokenPair Tokens);
