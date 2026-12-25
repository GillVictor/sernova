using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ServNova.Modules.Accounts.Features.Admin;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts;

/// <summary>Registration of the Accounts module: authentication (D47), current user (D33), SMS codes (D48).</summary>
public static class AccountsModule
{
    public static IServiceCollection AddAccountsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthSettings>().Bind(configuration.GetSection(AuthSettings.Section));
        services.AddMemoryCache();
        services.AddHttpContextAccessor();
        services.AddSingleton<SigningKeys>();
        services.AddSingleton<SmsPepper>();
        services.AddSingleton<PasswordHasher>();
        services.AddSingleton<PhoneRateLimiter>();
        services.AddSingleton<AccountCache>();
        services.AddSingleton<WebSession>();
        services.AddSingleton<ISmsSender, ConsoleSmsSender>();
        services.AddScoped<SmsCodes>();
        services.AddScoped<TokenService>();
        services.AddScoped<PermissionService>();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<ProviderDirectory>();
        services.TryAddScoped<ServNova.Modules.Accounts.Contracts.IReviewDirectory, NoReviews>();
        services.AddScoped<ServNova.Modules.Accounts.Contracts.IAccountSanctions, AccountSanctions>();
        services.AddScoped<ServNova.Modules.Accounts.Contracts.IUserDirectory, UserDirectory>();
        services.AddScoped<ServNova.Modules.Accounts.Contracts.IProviderDirectory>(p => p.GetRequiredService<ProviderDirectory>());
        services.AddScoped<ServNova.Modules.Accounts.Contracts.IMobileOperators, MobileOperators>();
        services.AddScoped<ServNova.Modules.Accounts.Contracts.ILocationDirectory>(p => p.GetRequiredService<ProviderDirectory>());
        services.AddScoped<ServNova.Modules.Accounts.Contracts.ICourierDirectory, CourierDirectory>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<SigningKeys, IOptions<AuthSettings>, TimeProvider>((options, keys, settings, clock) =>
            {
                options.MapInboundClaims = false; // keep "sub" as is
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = settings.Value.Issuer,
                    ValidAudience = settings.Value.Audience,
                    IssuerSigningKey = keys.Current,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    LifetimeValidator = (notBefore, expires, _, _) =>
                    {
                        var now = clock.GetUtcNow().UtcDateTime;
                        return (notBefore is null || notBefore <= now.AddSeconds(30)) && expires > now.AddSeconds(-30);
                    },
                };
            });
        services.AddAuthorization();
        return services;
    }

    /// <summary>Reads the secrets at startup: in Production a missing or short secret stops the API at once.</summary>
    public static void CheckSecrets(IServiceProvider services)
    {
        services.GetRequiredService<SigningKeys>();
        services.GetRequiredService<SmsPepper>();
    }

    /// <summary>After UseAuthentication: a suspended account is refused on every authenticated route (423).</summary>
    public static IApplicationBuilder UseAccountStatusCheck(this IApplicationBuilder app) =>
        app.UseMiddleware<AccountStatusMiddleware>();
}
