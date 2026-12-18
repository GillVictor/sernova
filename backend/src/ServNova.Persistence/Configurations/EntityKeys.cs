using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServNova.SharedKernel;

namespace ServNova.Persistence.Configurations;

internal static class EntityKeys
{
    /// <summary>Primary key on <see cref="Entity.Id"/>, a UUID v7 made by the application, never by the database.</summary>
    public static void Key<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : Entity
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
    }
}
