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
        // One payment per beneficiary and nature (state machine, section 4).
        builder.HasIndex(e => new { e.PrestationId, e.Nature, e.BeneficiaryId }).IsUnique();
        builder.HasIndex(e => new { e.ClientId, e.Status });
        builder.HasIndex(e => new { e.BeneficiaryId, e.Status });
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_payments_amount", "amount > 0");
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
