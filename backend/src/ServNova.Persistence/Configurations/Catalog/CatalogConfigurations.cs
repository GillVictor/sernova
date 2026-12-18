using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServNova.Modules.Catalog.Domain;
using ServNova.Persistence.Conventions;
using ServNova.SharedKernel;

namespace ServNova.Persistence.Configurations.Catalog;

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories", ModuleSchemas.Catalog);
        builder.Key();
        builder.HasOne<Category>().WithMany().HasForeignKey(e => e.ParentId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(e => e.Name).IsRequired().HasMaxLength(Category.MaxNameLength);
        builder.Property(e => e.NameKey).IsRequired().HasMaxLength(Category.MaxNameLength);
        // A name is unique under one parent; the roots share the "no parent" value (NULLS NOT DISTINCT).
        builder.HasIndex(e => new { e.ParentId, e.NameKey }).IsUnique().AreNullsDistinct(false);
        builder.Property(e => e.Order).HasColumnName("display_order");
        builder.AsText(e => e.Family, "family");
        builder.AsText(e => e.MinVerificationLevel, "min_verification_level");
    }
}

public sealed class AttributeDefinitionConfiguration : IEntityTypeConfiguration<AttributeDefinition>
{
    public void Configure(EntityTypeBuilder<AttributeDefinition> builder)
    {
        builder.ToTable("attribute_definitions", ModuleSchemas.Catalog);
        builder.Key();
        builder.HasOne<Category>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(e => e.Name).IsRequired().HasMaxLength(AttributeDefinition.MaxNameLength);
        builder.Property(e => e.NameKey).IsRequired().HasMaxLength(AttributeDefinition.MaxNameLength);
        builder.HasIndex(e => new { e.CategoryId, e.NameKey }).IsUnique();
        builder.AsText(e => e.ValueType, "value_type");
        builder.Property(e => e.Options).HasMaxLength(AttributeDefinition.MaxOptionsLength);
    }
}

public sealed class ProviderServiceConfiguration : IEntityTypeConfiguration<ProviderService>
{
    public void Configure(EntityTypeBuilder<ProviderService> builder)
    {
        // The provider lives in the Accounts module: no foreign key across modules (D51), the route checks it.
        builder.ToTable("provider_services", ModuleSchemas.Catalog);
        builder.HasKey(e => new { e.ProviderId, e.CategoryId });
        builder.HasOne<Category>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => e.CategoryId);
    }
}
