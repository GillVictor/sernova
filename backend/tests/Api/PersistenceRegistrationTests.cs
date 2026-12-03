using Microsoft.Extensions.DependencyInjection;
using ServNova.Persistence;

namespace ServNova.Api.Tests;

/// <summary>The API starts without a database; the clock and the context come from the container.</summary>
public class PersistenceRegistrationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public void The_clock_is_the_system_clock_from_the_container()
    {
        using var scope = factory.Services.CreateScope();

        Assert.Same(TimeProvider.System, scope.ServiceProvider.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public void Using_the_database_context_without_a_connection_string_says_what_is_missing()
    {
        using var scope = factory.Services.CreateScope();

        var error = Assert.Throws<InvalidOperationException>(() => { _ = scope.ServiceProvider.GetRequiredService<ServNovaDbContext>(); });

        Assert.Contains("ConnectionStrings:Default", error.Message, StringComparison.Ordinal);
    }
}
