using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ServNova.Api.Tests;

/// <summary>The OpenAPI document is served in Development, or in production only when switched on.</summary>
public class OpenApiTests
{
    private sealed class EnvFactory(string environment, string? enabled = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            // Production refuses to start without its secrets: test values, never used elsewhere.
            builder.UseSetting("Auth:SigningKey", Convert.ToBase64String(new byte[32]));
            builder.UseSetting("Auth:SmsCodePepper", Convert.ToBase64String(new byte[32]));
            builder.UseSetting("Files:LinkKey", Convert.ToBase64String(new byte[32]));
            if (enabled is not null) builder.UseSetting("OpenApi:Enabled", enabled);
        }
    }

    [Fact]
    public async Task In_development_the_document_lists_the_health_route()
    {
        using var factory = new EnvFactory("Development");
        var response = await factory.CreateClient().GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/v1/health", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task In_production_the_document_is_not_served_by_default()
    {
        using var factory = new EnvFactory("Production");
        var response = await factory.CreateClient().GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task In_production_the_document_is_served_when_explicitly_enabled()
    {
        using var factory = new EnvFactory("Production", enabled: "true");
        var response = await factory.CreateClient().GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task In_development_the_document_declares_the_bearer_scheme_for_the_authorize_button()
    {
        using var factory = new EnvFactory("Development");
        var document = await factory.CreateClient().GetStringAsync("/openapi/v1.json");

        Assert.Contains("\"securitySchemes\"", document, StringComparison.Ordinal);
        Assert.Contains("\"bearer\"", document, StringComparison.Ordinal);
    }

    [Fact]
    public async Task In_development_the_swagger_page_is_served()
    {
        using var factory = new EnvFactory("Development");
        var response = await factory.CreateClient().GetAsync("/swagger/index.html");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("swagger", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task In_production_the_swagger_page_is_never_served_even_with_the_document_enabled()
    {
        using var factory = new EnvFactory("Production", enabled: "true");
        var response = await factory.CreateClient().GetAsync("/swagger/index.html");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
