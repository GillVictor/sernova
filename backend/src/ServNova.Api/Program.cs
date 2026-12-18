using System.Text.Json.Serialization;
using FluentValidation;
using ServNova.Api.Cors;
using ServNova.Api.Errors;
using ServNova.Api.Logging;
using ServNova.Api.OpenApi;
using ServNova.Api.Persistence;
using ServNova.Api.RateLimiting;
using ServNova.Api.Startup;
using ServNova.Modules.Accounts;
using ServNova.Platform;
using ServNova.SharedKernel;

var builder = WebApplication.CreateBuilder(args);

builder.AddServNovaLogging();
builder.Services.AddControllers(options => options.Filters.Add<ValidationFilter>())
    .AddApplicationPart(typeof(AccountsModule).Assembly)
    .AddApplicationPart(typeof(PlatformModule).Assembly)
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()); // enumerations by name, as in the contract
        options.JsonSerializerOptions.Converters.Add(new PatchJsonConverterFactory());
    })
    .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = ModelStateProblems.Create);
builder.Services.AddValidatorsFromAssembly(typeof(AccountsModule).Assembly);
builder.Services.AddValidatorsFromAssembly(typeof(PlatformModule).Assembly);
builder.Services.AddExceptionHandler<DomainExceptionHandler>(); // business refusals first
builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemDetailsSetup.Customize);
builder.Services.AddServNovaCors(builder.Configuration);
builder.Services.AddServNovaRateLimiting(builder.Configuration);
builder.Services.AddServNovaOpenApi();
builder.Services.AddServNovaPersistence();
builder.Services.AddPlatformModule();
builder.Services.AddAccountsModule(builder.Configuration);

var app = builder.Build();

if (Commands.IsCommand(args))
    return await Commands.RunAsync(app, args);

AccountsModule.CheckSecrets(app.Services);
await Commands.RunStartupTasksAsync(app);

app.UseServNovaRequestLogging(); // first: every later line carries the TraceId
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
