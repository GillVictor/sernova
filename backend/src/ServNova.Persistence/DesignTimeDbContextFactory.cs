using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ServNova.Persistence;

/// <summary>
/// Lets <c>dotnet ef migrations add</c> and Visual Studio's <c>Add-Migration</c> build the model from this
/// project alone. Adding a migration does not connect to the database; to update a database, set
/// <c>ConnectionStrings__Default</c>.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ServNovaDbContext>
{
    public ServNovaDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Database=servnova_design";
        var options = new DbContextOptionsBuilder<ServNovaDbContext>().UseServNovaPostgres(connectionString).Options;
        return new ServNovaDbContext(options);
    }
}
