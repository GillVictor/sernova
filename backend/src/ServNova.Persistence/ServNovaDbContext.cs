using Microsoft.EntityFrameworkCore;

namespace ServNova.Persistence;

/// <summary>
/// The one database context of the modular monolith (D36). Each module brings its entity configurations,
/// in its own PostgreSQL schema; there are none yet in this first step.
/// </summary>
public sealed class ServNovaDbContext(DbContextOptions<ServNovaDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
    }
}
