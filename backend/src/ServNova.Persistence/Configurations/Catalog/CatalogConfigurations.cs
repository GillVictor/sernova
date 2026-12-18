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

public sealed class OfferConfiguration : IEntityTypeConfiguration<Offer>
{
    public void Configure(EntityTypeBuilder<Offer> builder)
    {
        // The provider lives in the Accounts module: no foreign key across modules (D51), the routes check it.
        builder.ToTable("offers", ModuleSchemas.Catalog);
        builder.Key();
        builder.HasOne<Category>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.ProviderId, e.Status });
        builder.HasIndex(e => new { e.Status, e.CategoryId });
        builder.Property(e => e.Title).IsRequired().HasMaxLength(Offer.MaxTitleLength);
        builder.Property(e => e.Description).IsRequired().HasMaxLength(Offer.MaxDescriptionLength);
        builder.AsText(e => e.Type, "type");
        builder.AsText(e => e.Modality, "modality");
        builder.AsText(e => e.PricingMode, "pricing_mode");
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.Currency).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.Property(e => e.RejectionReason).HasMaxLength(Offer.MaxRejectionLength);
        builder.PrimitiveCollection(e => e.HandoverModes).ElementType(t => t.HasConversion<string>());
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_offers_price", "price_amount IS NULL OR price_amount > 0");
            t.HasCheckConstraint("ck_offers_price_mode", "(pricing_mode = 'SurDevis') = (price_amount IS NULL)");
            t.HasCheckConstraint("ck_offers_delivery_fee", "delivery_fee_amount IS NULL OR delivery_fee_amount >= 0");
        });
        builder.Ignore(e => e.Price);
        builder.Ignore(e => e.DeliveryFee);
        builder.Ignore(e => e.IsGood);
        builder.HasMany(e => e.Attributes).WithOne().HasForeignKey(a => a.OfferId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Attributes).HasField("_attributes");
        builder.HasMany(e => e.Items).WithOne().HasForeignKey(i => i.OfferId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Items).HasField("_items");
    }
}

public sealed class OfferAttributeValueConfiguration : IEntityTypeConfiguration<OfferAttributeValue>
{
    public void Configure(EntityTypeBuilder<OfferAttributeValue> builder)
    {
        builder.ToTable("offer_attribute_values", ModuleSchemas.Catalog);
        builder.HasKey(e => new { e.OfferId, e.DefinitionId });
        builder.HasOne<AttributeDefinition>().WithMany().HasForeignKey(e => e.DefinitionId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(e => e.Value).IsRequired().HasMaxLength(OfferAttributeValue.MaxValueLength);
    }
}

public sealed class OfferItemConfiguration : IEntityTypeConfiguration<OfferItem>
{
    public void Configure(EntityTypeBuilder<OfferItem> builder)
    {
        builder.ToTable("offer_items", ModuleSchemas.Catalog);
        builder.Key();
        builder.Property(e => e.Designation).IsRequired().HasMaxLength(OfferItem.MaxDesignationLength);
        builder.ToTable(t => t.HasCheckConstraint("ck_offer_items_price", "price > 0"));
    }
}

public sealed class SlotConfiguration : IEntityTypeConfiguration<Slot>
{
    public void Configure(EntityTypeBuilder<Slot> builder)
    {
        builder.ToTable("slots", ModuleSchemas.Catalog);
        builder.Key();
        builder.HasIndex(e => new { e.ProviderId, e.Start });
        builder.Property(e => e.Start).HasColumnName("starts_at");
        builder.Property(e => e.End).HasColumnName("ends_at");
        builder.AsText(e => e.State, "state");
        builder.ToTable(t => t.HasCheckConstraint("ck_slots_range", "ends_at > starts_at"));
    }
}
