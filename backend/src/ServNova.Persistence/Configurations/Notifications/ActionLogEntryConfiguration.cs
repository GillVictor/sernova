using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServNova.Modules.Notifications.Domain;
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
