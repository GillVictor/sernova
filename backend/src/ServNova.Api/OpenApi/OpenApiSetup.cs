using Microsoft.OpenApi;

namespace ServNova.Api.OpenApi;

/// <summary>
/// OpenAPI document at <c>/openapi/v1.json</c>. Served in Development, and in other environments
/// only when <c>OpenApi__Enabled=true</c>: the schema of a production API is not published by default.
/// The Swagger page (<c>/swagger</c>, D71) is a Development tool only, whatever the configuration.
/// </summary>
public static class OpenApiSetup
{
    private const string BearerScheme = "Bearer";

    public static IServiceCollection AddServNovaOpenApi(this IServiceCollection services)
    {
        // Declares the access token (EP-004) so that the "Authorize" button of the Swagger page can send it.
        services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "accessToken returned by POST /api/v1/auth/login or /auth/verify-phone (15 minutes).",
            };
            document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(BearerScheme, document)] = [] }];
            return Task.CompletedTask;
        }));
        return services;
    }

    public static WebApplication MapServNovaOpenApi(this WebApplication app)
    {
        if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled"))
            app.MapOpenApi();
        if (app.Environment.IsDevelopment())
        {
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/openapi/v1.json", "ServNova API v1");
                options.RoutePrefix = "swagger";
                options.DocumentTitle = "ServNova API (développement)";
                options.EnablePersistAuthorization(); // the token survives a page reload
            });
        }

        return app;
    }
}
