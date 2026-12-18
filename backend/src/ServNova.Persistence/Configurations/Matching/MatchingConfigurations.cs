using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServNova.Modules.Matching.Domain;
using ServNova.Persistence.Conventions;
using ServNova.SharedKernel;

namespace ServNova.Persistence.Configurations.Matching;

public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        // Offer, client, provider and locality live in other modules: no foreign key across modules (D51).
        builder.ToTable("orders", ModuleSchemas.Matching);
        builder.Key();
        builder.Property(e => e.Reference).IsRequired().HasMaxLength(Order.MaxReferenceLength);
        builder.HasIndex(e => e.Reference).IsUnique();
        builder.Property(e => e.OfferTitle).IsRequired().HasMaxLength(Order.MaxTitleLength);
        builder.Property(e => e.Currency).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.AsText(e => e.HandoverMode, "handover_mode");
        builder.Property(e => e.Address).HasMaxLength(Order.MaxAddressLength);
        builder.AsText(e => e.PlannedPaymentMode, "planned_payment_mode");
        builder.Property(e => e.Details).HasMaxLength(Order.MaxDetailsLength);
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.Reason).HasMaxLength(Order.MaxReasonLength);
        builder.Property(e => e.Version).IsConcurrencyToken();
        builder.HasIndex(e => new { e.ClientId, e.Status });
        builder.HasIndex(e => new { e.ProviderId, e.Status });
        builder.HasIndex(e => new { e.Status, e.ExpiresAt });
        builder.ToTable(t => t.HasCheckConstraint("ck_orders_client_not_provider", "client_id <> provider_id"));
        builder.Ignore(e => e.LinesTotal);
        builder.OwnsMany(e => e.Lines, line =>
        {
            line.ToTable("order_lines", ModuleSchemas.Matching);
            line.WithOwner().HasForeignKey(l => l.OrderId);
            line.HasKey(l => new { l.OrderId, l.ItemId });
            line.Property(l => l.Designation).IsRequired().HasMaxLength(120);
            line.ToTable(t =>
            {
                t.HasCheckConstraint("ck_order_lines_quantity", "quantity >= 1");
                t.HasCheckConstraint("ck_order_lines_unit_price", "unit_price >= 0");
            });
        });
        builder.Navigation(e => e.Lines).HasField("_lines");
    }
}
