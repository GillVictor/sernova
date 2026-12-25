using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServNova.Modules.Payments.Domain;
using ServNova.Persistence.Conventions;
using ServNova.SharedKernel;

namespace ServNova.Persistence.Configurations.Payments;

/// <summary>Table payments.payments (Paiement). Prestation and people live in other modules: no foreign key (D51).</summary>
public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", ModuleSchemas.Payments);
        builder.Key();
        builder.Property(e => e.PrestationReference).IsRequired().HasMaxLength(Payment.MaxReferenceLength);
        builder.AsText(e => e.Nature, "nature");
        builder.AsText(e => e.Status, "status");
        builder.AsText(e => e.Mode, "mode");
        builder.AsText(e => e.Operator, "operator");
        builder.Property(e => e.Currency).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.Property(e => e.CommissionRate).HasPrecision(5, 2);
        builder.Property(e => e.Version).IsConcurrencyToken();
        builder.Ignore(e => e.Total);
        // One payment per beneficiary and nature (state machine, section 4), and one per accepted supplementary quote (D91).
        builder.HasIndex(e => new { e.PrestationId, e.Nature, e.BeneficiaryId }).IsUnique().HasFilter("nature <> 'Complement'");
        builder.HasIndex(e => e.QuoteId).IsUnique();
        builder.HasIndex(e => new { e.ClientId, e.Status });
        builder.HasIndex(e => new { e.BeneficiaryId, e.Status });
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_payments_amount", "amount > 0");
            t.HasCheckConstraint("ck_payments_quote", "(nature = 'Complement') = (quote_id IS NOT NULL)");
            t.HasCheckConstraint("ck_payments_client_not_beneficiary", "client_id <> beneficiary_id");
            t.HasCheckConstraint("ck_payments_mode_when_declared", "status = 'Attendu' OR mode IS NOT NULL");
            t.HasCheckConstraint("ck_payments_confirmed_at", "status <> 'Confirme' OR confirmed_at IS NOT NULL");
        });
    }
}

/// <summary>Table payments.commissions (Commission): one per confirmed payment.</summary>
public sealed class CommissionConfiguration : IEntityTypeConfiguration<Commission>
{
    public void Configure(EntityTypeBuilder<Commission> builder)
    {
        builder.ToTable("commissions", ModuleSchemas.Payments);
        builder.Key();
        builder.HasOne<Payment>().WithOne().HasForeignKey<Commission>(e => e.PaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => e.PaymentId).IsUnique();
        builder.Property(e => e.PrestationReference).IsRequired().HasMaxLength(Payment.MaxReferenceLength);
        builder.Property(e => e.Currency).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.Property(e => e.Rate).HasPrecision(5, 2);
        builder.AsText(e => e.Status, "status");
        builder.HasIndex(e => new { e.BeneficiaryId, e.Status });
        builder.Ignore(e => e.Total);
        builder.Ignore(e => e.BaseAmount);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_commissions_amount", "amount >= 0 AND base > 0 AND amount <= base");
            t.HasCheckConstraint("ck_commissions_due_at", "status <> 'Due' OR due_at IS NOT NULL");
            t.HasCheckConstraint("ck_commissions_rank", "rank >= 1");
        });
    }
}

/// <summary>Table payments.mandates (MandatPrelevement): one pending or approved mandate per beneficiary at most.</summary>
public sealed class MandateConfiguration : IEntityTypeConfiguration<Mandate>
{
    public void Configure(EntityTypeBuilder<Mandate> builder)
    {
        builder.ToTable("mandates", ModuleSchemas.Payments);
        builder.Key();
        builder.AsText(e => e.Operator, "operator");
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.MaskedNumber).IsRequired().HasMaxLength(Mandate.MaxMaskedNumberLength);
        builder.Property(e => e.OperatorReference).HasMaxLength(Mandate.MaxReferenceLength);
        builder.HasIndex(e => new { e.Operator, e.OperatorReference }).IsUnique().HasFilter("operator_reference IS NOT NULL");
        builder.HasIndex(e => e.BeneficiaryId).IsUnique().HasFilter("status IN ('EnAttenteApprobation', 'Approuve')").HasDatabaseName("ux_mandates_one_active");
        builder.Ignore(e => e.IsActive);
    }
}

/// <summary>Table payments.collections (TransactionEncaissement).</summary>
public sealed class CollectionConfiguration : IEntityTypeConfiguration<CollectionAttempt>
{
    public void Configure(EntityTypeBuilder<CollectionAttempt> builder)
    {
        builder.ToTable("collections", ModuleSchemas.Payments);
        builder.Key();
        builder.HasOne<Commission>().WithMany().HasForeignKey(e => e.CommissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Mandate>().WithMany().HasForeignKey(e => e.MandateId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(e => e.IdempotencyKey).IsRequired().HasMaxLength(CollectionAttempt.MaxKeyLength);
        builder.HasIndex(e => e.IdempotencyKey).IsUnique();
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.Cause).HasMaxLength(CollectionAttempt.MaxCauseLength);
        builder.Property(e => e.OperatorReference).HasMaxLength(Mandate.MaxReferenceLength);
        builder.HasIndex(e => new { e.CommissionId, e.Attempt }).IsUnique();
        // Never two successful debits for one commission.
        builder.HasIndex(e => e.CommissionId).IsUnique().HasFilter("status = 'Reussi'").HasDatabaseName("ux_collections_one_success");
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_collections_attempt", "attempt >= 1");
            t.HasCheckConstraint("ck_collections_cause", "status <> 'Echoue' OR cause IS NOT NULL");
        });
    }
}

/// <summary>Table payments.webhook_events (EvenementWebhook): a callback already received has no effect.</summary>
public sealed class WebhookEventConfiguration : IEntityTypeConfiguration<WebhookEvent>
{
    public void Configure(EntityTypeBuilder<WebhookEvent> builder)
    {
        builder.ToTable("webhook_events", ModuleSchemas.Payments);
        builder.Key();
        builder.AsText(e => e.Operator, "operator");
        builder.Property(e => e.EventId).IsRequired().HasMaxLength(WebhookEvent.MaxEventIdLength);
        builder.Property(e => e.Payload).IsRequired();
        builder.HasIndex(e => new { e.Operator, e.EventId }).IsUnique().HasFilter("signature_valid");
    }
}

/// <summary>Table payments.disputes (Litige): one per prestation (dictionary, Contraintes).</summary>
public sealed class DisputeConfiguration : IEntityTypeConfiguration<Dispute>
{
    public void Configure(EntityTypeBuilder<Dispute> builder)
    {
        builder.ToTable("disputes", ModuleSchemas.Payments);
        builder.Key();
        builder.HasIndex(e => e.PrestationId).IsUnique();
        builder.HasIndex(e => new { e.Status, e.OpenedAt });
        builder.AsText(e => e.Reason, "reason");
        builder.AsText(e => e.Status, "status");
        builder.AsText(e => e.Decision, "decision");
        builder.Property(e => e.Description).IsRequired().HasMaxLength(Dispute.MaxDescriptionLength);
        builder.Property(e => e.DecisionReason).HasMaxLength(Dispute.MaxDecisionReasonLength);
        builder.Property(e => e.Version).IsConcurrencyToken();
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_disputes_parties", "opened_by <> target_id");
            t.HasCheckConstraint("ck_disputes_decided", "status <> 'Resolu' OR (decision IS NOT NULL AND decision_reason IS NOT NULL AND decided_at IS NOT NULL)");
            t.HasCheckConstraint("ck_disputes_handled", "status = 'Ouvert' OR handled_by IS NOT NULL");
        });
    }
}

/// <summary>Table payments.dispute_evidence (Justificatif of a Litige): a file or an https link.</summary>
public sealed class DisputeEvidenceConfiguration : IEntityTypeConfiguration<DisputeEvidence>
{
    public void Configure(EntityTypeBuilder<DisputeEvidence> builder)
    {
        builder.ToTable("dispute_evidence", ModuleSchemas.Payments);
        builder.Key();
        builder.HasOne<Dispute>().WithMany().HasForeignKey(e => e.DisputeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => e.DisputeId);
        builder.HasIndex(e => e.FileId).HasFilter("file_id IS NOT NULL");
        builder.Property(e => e.Link).HasMaxLength(DisputeEvidence.MaxLinkLength);
        builder.Property(e => e.Description).HasMaxLength(DisputeEvidence.MaxDescriptionLength);
        builder.ToTable(t => t.HasCheckConstraint("ck_dispute_evidence_one_source", "(file_id IS NULL) <> (link IS NULL)"));
    }
}

/// <summary>Table payments.reviews (Evaluation): one per author and prestation.</summary>
public sealed class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> builder)
    {
        builder.ToTable("reviews", ModuleSchemas.Payments);
        builder.Key();
        builder.HasIndex(e => new { e.PrestationId, e.AuthorId }).IsUnique();
        builder.HasIndex(e => new { e.TargetId, e.Status });
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.Comment).HasMaxLength(Review.MaxCommentLength);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_reviews_rating", "rating BETWEEN 1 AND 5");
            t.HasCheckConstraint("ck_reviews_parties", "author_id <> target_id");
        });
    }
}
