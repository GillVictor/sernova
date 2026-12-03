using Microsoft.EntityFrameworkCore;
using ServNova.Persistence.Conventions;

namespace ServNova.Persistence;

/// <summary>
/// The one database context of the modular monolith (D36). Each module's tables are configured in
/// <c>Configurations/&lt;Module&gt;</c>, in the module's own PostgreSQL schema.
/// </summary>
public sealed class ServNovaDbContext(DbContextOptions<ServNovaDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ServNovaDbContext).Assembly);
        modelBuilder.ApplySnakeCaseNames(); // after the configurations, so it renames what they declared
    }
}
