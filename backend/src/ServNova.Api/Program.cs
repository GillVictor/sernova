using System.Text.Json.Serialization;
using FluentValidation;
using ServNova.Api.Cors;
using ServNova.Api.Errors;
using ServNova.Api.Logging;
using ServNova.Api.OpenApi;
using ServNova.Api.Persistence;
using ServNova.Api.RateLimiting;
using ServNova.Api.Security;
using ServNova.Api.Startup;
using ServNova.Modules.Accounts;
using ServNova.Modules.Catalog;
using ServNova.Platform;
using ServNova.SharedKernel;

var builder = WebApplication.CreateBuilder(args);

builder.AddServNovaLogging();
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false); // no product banner (OWASP review, D82)
builder.Services.AddControllers(options => options.Filters.Add<ValidationFilter>())
    .AddApplicationPart(typeof(AccountsModule).Assembly)
    .AddApplicationPart(typeof(CatalogModule).Assembly)
    .AddApplicationPart(typeof(PlatformModule).Assembly)
    .AddApplicationPart(typeof(ServNova.Modules.Notifications.NotificationsModule).Assembly)
    .AddApplicationPart(typeof(ServNova.Modules.Transactions.TransactionsModule).Assembly)
    .AddApplicationPart(typeof(ServNova.Modules.Matching.MatchingModule).Assembly)
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()); // enumerations by name, as in the contract
        options.JsonSerializerOptions.Converters.Add(new PatchJsonConverterFactory());
    })
    .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = ModelStateProblems.Create);
builder.Services.AddValidatorsFromAssembly(typeof(AccountsModule).Assembly);
builder.Services.AddValidatorsFromAssembly(typeof(CatalogModule).Assembly);
builder.Services.AddValidatorsFromAssembly(typeof(PlatformModule).Assembly);
builder.Services.AddValidatorsFromAssembly(typeof(ServNova.Modules.Transactions.TransactionsModule).Assembly);
builder.Services.AddValidatorsFromAssembly(typeof(ServNova.Modules.Matching.MatchingModule).Assembly);
builder.Services.AddValidatorsFromAssembly(typeof(ServNova.Modules.Payments.PaymentsModule).Assembly);
builder.Services.AddExceptionHandler<DomainExceptionHandler>(); // business refusals first
builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemDetailsSetup.Customize);
builder.Services.AddServNovaCors(builder.Configuration);
builder.Services.AddServNovaRateLimiting(builder.Configuration);
builder.Services.AddServNovaOpenApi();
builder.Services.AddServNovaPersistence();
builder.Services.AddPlatformModule(builder.Configuration);
builder.Services.AddAccountsModule(builder.Configuration);
builder.Services.AddCatalogModule();
ServNova.Modules.Notifications.NotificationsModule.AddNotificationsModule(builder.Services);
ServNova.Modules.Transactions.TransactionsModule.AddTransactionsModule(builder.Services);
ServNova.Modules.Matching.MatchingModule.AddMatchingModule(builder.Services);
ServNova.Modules.Payments.PaymentsModule.AddPaymentsModule(builder.Services, builder.Configuration);
builder.Services.AddSingleton<ServNova.Api.Startup.ScheduledTaskRunner>();
builder.Services.AddHostedService(p => p.GetRequiredService<ServNova.Api.Startup.ScheduledTaskRunner>());

var app = builder.Build();

if (Commands.IsCommand(args))
    return await Commands.RunAsync(app, args);

AccountsModule.CheckSecrets(app.Services);
app.Services.GetRequiredService<ServNova.Platform.Files.FileLinks>(); // Files__LinkKey, required in Production
await Commands.RunStartupTasksAsync(app);

app.UseServNovaRequestLogging(); // first: every later line carries the TraceId
app.UseServNovaSecurityHeaders(); // on every answer, errors included
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors(); // before the rate limiter: a preflight must not use up the quota
app.UseAuthentication();
app.UseAccountStatusCheck(); // a suspended account stops here (423)
app.UseRateLimiter();
app.UseAuthorization();
app.MapServNovaOpenApi();
app.MapControllers();

await app.RunAsync();
return 0;

// Makes the entry point visible to WebApplicationFactory<Program> in the tests.
public partial class Program;
