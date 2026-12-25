using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServNova.Modules.Transactions.Domain;
using ServNova.Persistence.Conventions;
using ServNova.SharedKernel;

namespace ServNova.Persistence.Configurations.Transactions;

public sealed class PrestationConfiguration : IEntityTypeConfiguration<Prestation>
{
    public void Configure(EntityTypeBuilder<Prestation> builder)
    {
        // Order, proposal, parties and slot live in other modules: no foreign key across modules (D51).
        builder.ToTable("prestations", ModuleSchemas.Transactions);
        builder.Key();
        builder.Property(e => e.Reference).IsRequired().HasMaxLength(Prestation.MaxReferenceLength);
        builder.HasIndex(e => e.Reference).IsUnique();
        builder.AsText(e => e.Origin, "origin");
        builder.HasIndex(e => e.OrderId).IsUnique();
        builder.HasIndex(e => e.ProposalId).IsUnique();
        builder.HasIndex(e => e.SlotId).IsUnique();
        builder.Property(e => e.Title).IsRequired().HasMaxLength(Prestation.MaxTitleLength);
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.Version).IsConcurrencyToken();
        builder.HasIndex(e => new { e.ClientId, e.Status });
        builder.HasIndex(e => new { e.ProviderId, e.Status });
        builder.Ignore(e => e.IsFinal);
        builder.Ignore(e => e.AcceptsMessages);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_prestations_client_not_provider", "client_id <> provider_id");
            t.HasCheckConstraint("ck_prestations_one_origin", "(order_id IS NOT NULL) <> (proposal_id IS NOT NULL)");
        });

        // ConditionsFigees: one row per prestation, written once (the domain offers no way to change it).
        builder.OwnsOne(e => e.Terms, terms =>
        {
            terms.ToTable("frozen_terms", ModuleSchemas.Transactions);
            terms.WithOwner().HasForeignKey("PrestationId");
            terms.Property<Guid>("PrestationId").HasColumnName("prestation_id");
            terms.HasKey("PrestationId");
            terms.Property(t => t.Description).IsRequired().HasMaxLength(FrozenTerms.MaxDescriptionLength);
            terms.Property(t => t.Currency).IsRequired().HasMaxLength(3).IsFixedLength();
            terms.Property(t => t.Delay).HasMaxLength(FrozenTerms.MaxDelayLength);
            terms.Property(t => t.Place).HasMaxLength(FrozenTerms.MaxPlaceLength);
            terms.Property(t => t.Modality).HasConversion<string>().HasMaxLength(20);
            terms.Property(t => t.HandoverMode).HasConversion<string?>().HasMaxLength(30);
            terms.Property(t => t.CommissionRate).HasPrecision(5, 2);
            terms.Ignore(t => t.Total);
            terms.Ignore(t => t.DepositAmount);
            terms.Ignore(t => t.DeliveryFeeAmount);
            terms.ToTable(t =>
            {
                t.HasCheckConstraint("ck_frozen_terms_price", "price >= 0");
                t.HasCheckConstraint("ck_frozen_terms_deposit", "deposit IS NULL OR (deposit >= 0 AND deposit < price)");
                t.HasCheckConstraint("ck_frozen_terms_delivery_fee", "delivery_fee IS NULL OR delivery_fee >= 0");
            });
        });
        builder.Navigation(e => e.Terms).IsRequired();

        // The quote of the terms (D91), frozen with them.
        builder.OwnsMany(e => e.QuoteLines, line => line.QuoteLines("quote_lines", ModuleSchemas.Transactions, "PrestationId"));
        builder.Navigation(e => e.QuoteLines).HasField("_quoteLines");
    }
}

/// <summary>Table transactions.supplementary_quotes (DevisComplementaire, D91): one waiting for the client at most.</summary>
public sealed class SupplementaryQuoteConfiguration : IEntityTypeConfiguration<SupplementaryQuote>
{
    public void Configure(EntityTypeBuilder<SupplementaryQuote> builder)
    {
        builder.ToTable("supplementary_quotes", ModuleSchemas.Transactions);
        builder.Key();
        builder.HasOne<Prestation>().WithMany().HasForeignKey(e => e.PrestationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => e.PrestationId);
        builder.HasIndex(e => e.PrestationId, "ux_supplementary_quotes_one_pending").IsUnique().HasFilter("status = 'EnAttente'");
        builder.Property(e => e.Currency).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.Property(e => e.Reason).IsRequired().HasMaxLength(SupplementaryQuote.MaxReasonLength);
        builder.Property(e => e.RefusalReason).HasMaxLength(SupplementaryQuote.MaxReasonLength);
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.Version).IsConcurrencyToken();
        builder.Ignore(e => e.Total);
        builder.ToTable(t => t.HasCheckConstraint("ck_supplementary_quotes_decided", "(status = 'EnAttente') = (decided_at IS NULL)"));
        builder.OwnsMany(e => e.Lines, line => line.QuoteLines("supplementary_quote_lines", ModuleSchemas.Transactions, "SupplementaryQuoteId"));
        builder.Navigation(e => e.Lines).HasField("_lines");
    }
}

public sealed class EvidenceConfiguration : IEntityTypeConfiguration<Evidence>
{
    public void Configure(EntityTypeBuilder<Evidence> builder)
    {
        builder.ToTable("evidence", ModuleSchemas.Transactions);
        builder.Key();
        builder.HasOne<Prestation>().WithMany().HasForeignKey(e => e.PrestationId).OnDelete(DeleteBehavior.Restrict);
        builder.AsText(e => e.Type, "type");
        builder.Property(e => e.Link).HasMaxLength(Evidence.MaxLinkLength);
        builder.Property(e => e.Description).HasMaxLength(Evidence.MaxDescriptionLength);
        builder.HasIndex(e => e.FileId);
        builder.ToTable(t => t.HasCheckConstraint("ck_evidence_file_or_link", "(file_id IS NOT NULL) <> (link IS NOT NULL)"));
    }
}

/// <summary>Table transactions.status_history (HistoriqueStatut). Append only, enforced by a database trigger.</summary>
public sealed class StatusHistoryEntryConfiguration : IEntityTypeConfiguration<StatusHistoryEntry>
{
    public void Configure(EntityTypeBuilder<StatusHistoryEntry> builder)
    {
        builder.ToTable("status_history", ModuleSchemas.Transactions);
        builder.Key();
        builder.AsText(e => e.ObjectType, "object_type");
        builder.Property(e => e.From).HasColumnName("previous_status").HasMaxLength(StatusHistoryEntry.MaxStatusLength);
        builder.Property(e => e.To).HasColumnName("new_status").IsRequired().HasMaxLength(StatusHistoryEntry.MaxStatusLength);
        builder.Property(e => e.Reason).HasMaxLength(StatusHistoryEntry.MaxReasonLength);
        builder.Ignore(e => e.At);
        builder.Property(e => e.Sequence).HasColumnName("sequence");
        builder.ToTable(t => t.HasCheckConstraint("ck_status_history_sequence", "sequence >= 1"));
        builder.HasIndex(e => new { e.ObjectId, e.Sequence }).IsUnique();
        builder.HasIndex(e => new { e.ObjectType, e.ObjectId });
    }
}

/// <summary>Table transactions.deliveries (Livraison, D60, D78): one per sale delivered by ServNova.</summary>
public sealed class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
    public void Configure(EntityTypeBuilder<Delivery> builder)
    {
        // Courier and localities live in Accounts: no foreign key across modules (D51).
        builder.ToTable("deliveries", ModuleSchemas.Transactions);
        builder.Key();
        builder.HasOne<Prestation>().WithMany().HasForeignKey(e => e.PrestationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => e.PrestationId).IsUnique();
        builder.Property(e => e.PickupPoint).IsRequired().HasMaxLength(Delivery.MaxPointLength);
        builder.Property(e => e.DropoffPoint).IsRequired().HasMaxLength(Delivery.MaxPointLength);
        builder.Property(e => e.Currency).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.CodeSalt).IsRequired().HasMaxLength(Delivery.SaltLength);
        builder.Property(e => e.Version).IsConcurrencyToken();
        builder.Ignore(e => e.IsFinal);
        builder.Ignore(e => e.IsTrackable);
        builder.Ignore(e => e.FeeAmount);
        builder.HasIndex(e => new { e.Status, e.ExpiresAt });
        builder.HasIndex(e => e.CourierId);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_deliveries_fee", "fee >= 0");
            t.HasCheckConstraint("ck_deliveries_attempts", "code_attempts >= 0");
            t.HasCheckConstraint("ck_deliveries_courier", "status IN ('EnAttenteLivreur', 'Expiree', 'Annulee') OR courier_id IS NOT NULL");
        });
    }
}

/// <summary>D90: one row per delivery, replaced at each sending and erased at the end: never a track.</summary>
public sealed class CourierPositionConfiguration : IEntityTypeConfiguration<CourierPosition>
{
    public void Configure(EntityTypeBuilder<CourierPosition> builder)
    {
        builder.ToTable("courier_positions", ModuleSchemas.Transactions, t =>
        {
            t.HasCheckConstraint("ck_courier_positions_latitude", "latitude BETWEEN -90 AND 90");
            t.HasCheckConstraint("ck_courier_positions_longitude", "longitude BETWEEN -180 AND 180");
        });
        builder.HasKey(e => e.DeliveryId);
        builder.Property(e => e.DeliveryId).ValueGeneratedNever();
        builder.HasOne<Delivery>().WithOne().HasForeignKey<CourierPosition>(e => e.DeliveryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(e => e.ReceivedAt);
    }
}

/// <summary>Table transactions.messages (Message, D89). A trigger lets only <c>read_at</c> change, once.</summary>
public sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("messages", ModuleSchemas.Transactions);
        builder.Key();
        builder.HasOne<Prestation>().WithMany().HasForeignKey(e => e.PrestationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(e => e.Text).IsRequired().HasMaxLength(Message.MaxTextLength);
        builder.HasIndex(e => new { e.PrestationId, e.Id });
        builder.HasIndex(e => new { e.PrestationId, e.AuthorId }).HasFilter("read_at IS NULL").HasDatabaseName("ix_messages_unread");
    }
}
