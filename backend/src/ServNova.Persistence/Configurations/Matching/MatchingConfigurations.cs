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

/// <summary>Table matching.requests (Demande). Client, service and locality live in other modules: no foreign key (D51).</summary>
public sealed class ServiceRequestConfiguration : IEntityTypeConfiguration<ServiceRequest>
{
    public void Configure(EntityTypeBuilder<ServiceRequest> builder)
    {
        builder.ToTable("requests", ModuleSchemas.Matching);
        builder.Key();
        builder.Property(e => e.Title).IsRequired().HasMaxLength(ServiceRequest.MaxTitleLength);
        builder.Property(e => e.Description).IsRequired().HasMaxLength(ServiceRequest.MaxDescriptionLength);
        builder.Property(e => e.Currency).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.AsText(e => e.Status, "status");
        builder.AsText(e => e.Place, "place");
        builder.Property(e => e.Version).IsConcurrencyToken();
        builder.HasIndex(e => new { e.ClientId, e.Status });
        builder.HasIndex(e => new { e.CategoryId, e.Status, e.ExpiresAt });
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_requests_budget", "budget IS NULL OR budget > 0");
            t.HasCheckConstraint("ck_requests_cap", "max_proposals > 0 AND active_proposals >= 0 AND active_proposals <= max_proposals");
            t.HasCheckConstraint("ck_requests_expires", "expires_at > created_at");
        });
    }
}

/// <summary>Table matching.proposals (Proposition): one per provider and request; at most one selected per request.</summary>
public sealed class ProposalConfiguration : IEntityTypeConfiguration<Proposal>
{
    public void Configure(EntityTypeBuilder<Proposal> builder)
    {
        builder.ToTable("proposals", ModuleSchemas.Matching);
        builder.Key();
        builder.HasOne<ServiceRequest>().WithMany().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.RequestId, e.ProviderId }).IsUnique();
        builder.HasIndex(e => e.RequestId).IsUnique().HasFilter("status = 'Retenue'").HasDatabaseName("ux_proposals_one_selected");
        builder.HasIndex(e => new { e.ProviderId, e.Status });
        builder.Property(e => e.Currency).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.Property(e => e.Delay).HasMaxLength(Proposal.MaxDelayLength);
        builder.Property(e => e.Conditions).HasMaxLength(Proposal.MaxConditionsLength);
        builder.Property(e => e.Reason).HasMaxLength(Proposal.MaxReasonLength);
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.Version).IsConcurrencyToken();
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_proposals_price", "price > 0");
            t.HasCheckConstraint("ck_proposals_deposit", "deposit IS NULL OR (deposit > 0 AND deposit < price)");
        });
        builder.OwnsMany(e => e.QuoteLines, line => line.QuoteLines("proposal_quote_lines", ModuleSchemas.Matching, "ProposalId"));
        builder.Navigation(e => e.QuoteLines).HasField("_quoteLines");
    }
}
