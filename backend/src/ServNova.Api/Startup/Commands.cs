using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Features.Admin;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Persistence;
using ServNova.Persistence.Seed;
using ServNova.SharedKernel;

namespace ServNova.Api.Startup;

/// <summary>
/// Explicit maintenance commands (D49), run instead of the web server:
/// <c>db:migrate</c>, <c>db:seed</c>, <c>db:demo</c> (development only, D74), <c>admin:grant &lt;phone&gt; &lt;code&gt;...</c>.
/// </summary>
public static class Commands
{
    public static bool IsCommand(string[] args) =>
        args is { Length: > 0 } && args[0] is "db:migrate" or "db:seed" or "db:demo" or "admin:grant";

    public static async Task<int> RunAsync(WebApplication app, string[] args)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(args);
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        switch (args[0])
        {
            case "db:migrate":
                await services.GetRequiredService<ServNovaDbContext>().Database.MigrateAsync();
                Console.WriteLine("Migrations applied.");
                return 0;
            case "db:seed":
                await services.GetRequiredService<ReferenceDataSeeder>()
                    .SeedAsync(allowUnverifiedCoordinates: !app.Environment.IsProduction());
                Console.WriteLine("Reference data loaded.");
                return 0;
            case "db:demo":
                if (app.Environment.IsProduction())
                {
                    await Console.Error.WriteLineAsync("db:demo is refused in Production (D74).");
                    return 1;
                }

                await services.GetRequiredService<ServNovaDbContext>().Database.MigrateAsync();
                await services.GetRequiredService<ReferenceDataSeeder>().SeedAsync(allowUnverifiedCoordinates: true);
                await services.GetRequiredService<DemoDataSeeder>().SeedAsync();
                Console.WriteLine("Demo data loaded:");
                foreach (var account in DemoDataSeeder.Accounts)
                    Console.WriteLine($"  {account.Role,-15} {account.Phone}  {account.Password}");
                return 0;
            default:
                return await GrantAsync(services, args[1..]);
        }
    }

    /// <summary>The only way to create the first administrator outside development (D49): the account must exist and be verified.</summary>
    private static async Task<int> GrantAsync(IServiceProvider services, string[] args)
    {
        if (args.Length < 2)
        {
            await Console.Error.WriteLineAsync("Usage: admin:grant <phone E.164> <permission code>...");
            return 2;
        }

        var db = services.GetRequiredService<IAccountsDb>();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Phone == args[0]);
        if (user is null || !user.PhoneVerified)
        {
            await Console.Error.WriteLineAsync("No verified account has this phone number.");
            return 1;
        }

        var held = await db.UserPermissions.Where(p => p.UserId == user.Id).Select(p => p.Permission!.Code).ToListAsync();
        try
        {
            var codes = await services.GetRequiredService<PermissionService>()
                .ReplaceAsync(null, user.Id, held.Union(args[1..], StringComparer.Ordinal).ToList(), "cli", CancellationToken.None);
            Console.WriteLine("Permissions: " + string.Join(", ", codes));
            return 0;
        }
        catch (DomainException e)
        {
            await Console.Error.WriteLineAsync("Refused: " + e.Code);
            return 1;
        }
    }

    /// <summary>
    /// Development and tests only: <c>Seed:OnStartup</c> migrates and loads the reference data, <c>Seed:Demo</c>
    /// adds the demonstration accounts (D74), and <c>Bootstrap:AdminPhone</c> gives every permission to that
    /// verified account. All are refused in Production.
    /// </summary>
    public static async Task RunStartupTasksAsync(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var seed = app.Configuration.GetValue<bool>("Seed:OnStartup");
        var demo = app.Configuration.GetValue<bool>("Seed:Demo");
        var adminPhone = app.Configuration["Bootstrap:AdminPhone"];
        if (!seed && !demo && string.IsNullOrWhiteSpace(adminPhone))
            return;
        if (app.Environment.IsProduction())
            throw new InvalidOperationException("Seed:OnStartup, Seed:Demo and Bootstrap:AdminPhone are refused in Production (D49).");

        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (seed)
        {
            await services.GetRequiredService<ServNovaDbContext>().Database.MigrateAsync();
            await services.GetRequiredService<ReferenceDataSeeder>().SeedAsync(allowUnverifiedCoordinates: true);
        }

        if (demo)
            await services.GetRequiredService<DemoDataSeeder>().SeedAsync();

        if (!string.IsNullOrWhiteSpace(adminPhone))
        {
            var db = services.GetRequiredService<IAccountsDb>();
            var user = await db.Users.SingleOrDefaultAsync(u => u.Phone == adminPhone && u.PhoneVerified);
            if (user is not null)
            {
                var all = await db.Permissions.Select(p => p.Code).ToListAsync();
                await services.GetRequiredService<PermissionService>().ReplaceAsync(null, user.Id, all, "bootstrap", CancellationToken.None);
            }
        }
    }
}
