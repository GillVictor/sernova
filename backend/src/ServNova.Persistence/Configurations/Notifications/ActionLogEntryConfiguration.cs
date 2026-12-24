using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServNova.Modules.Notifications.Domain;
using ServNova.Persistence.Conventions;
using ServNova.SharedKernel;

namespace ServNova.Persistence.Configurations.Notifications;

/// <summary>Table notifications.action_log (dictionary: JournalAction). Append only, enforced by a database trigger.</summary>
public sealed class ActionLogEntryConfiguration : IEntityTypeConfiguration<ActionLogEntry>
{
    public void Configure(EntityTypeBuilder<ActionLogEntry> builder)
    {
        builder.ToTable("action_log", ModuleSchemas.Notifications);

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever(); // UUID v7 made by the application

        builder.Property(e => e.Action).IsRequired().HasMaxLength(ActionLogEntry.MaxActionLength);
        builder.Property(e => e.ObjectType).IsRequired().HasMaxLength(ActionLogEntry.MaxObjectTypeLength);
        builder.Property(e => e.ObjectId).IsRequired().HasMaxLength(ActionLogEntry.MaxObjectIdLength);
        builder.Property(e => e.Details).HasColumnType("jsonb");
        builder.Property(e => e.IpAddress).HasMaxLength(ActionLogEntry.MaxIpAddressLength);

        // "What happened to this object?" is the usual question.
        builder.HasIndex(e => new { e.ObjectType, e.ObjectId });
    }
}

/// <summary>Table notifications.notifications (dictionary: Notification).</summary>
public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        // The recipient, the prestation and the request live in other modules: no foreign key (D51).
        builder.ToTable("notifications", ModuleSchemas.Notifications);
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Content).IsRequired().HasMaxLength(Notification.MaxContentLength);
        builder.Property(e => e.TemplateKey).IsRequired().HasMaxLength(Notification.MaxTemplateKeyLength);
        builder.AsText(e => e.Type, "type");
        builder.AsText(e => e.Channel, "channel");
        builder.AsText(e => e.Status, "status");
        builder.HasIndex(e => new { e.RecipientId, e.Read });
    }
}
