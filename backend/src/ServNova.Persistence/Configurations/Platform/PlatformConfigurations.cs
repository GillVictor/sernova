using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServNova.Persistence.Conventions;
using ServNova.Platform;
using ServNova.Platform.Files;

namespace ServNova.Persistence.Configurations.Platform;

public sealed class PlatformParameterConfiguration : IEntityTypeConfiguration<PlatformParameter>
{
    public void Configure(EntityTypeBuilder<PlatformParameter> builder)
    {
        builder.ToTable("parameters", PlatformSchema.Name);
        builder.Key();
        builder.Property(e => e.Key).IsRequired().HasMaxLength(60);
        builder.HasIndex(e => e.Key).IsUnique();
        builder.Property(e => e.Value).IsRequired().HasMaxLength(200);
        builder.Property(e => e.Unit).IsRequired().HasMaxLength(20);
        builder.Property(e => e.Description).IsRequired().HasMaxLength(300);
    }
}

public sealed class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public void Configure(EntityTypeBuilder<StoredFile> builder)
    {
        builder.ToTable("files", PlatformSchema.Name);
        builder.Key();
        builder.AsText(e => e.Purpose, "purpose");
        builder.Property(e => e.StorageKey).IsRequired().HasMaxLength(200);
        builder.HasIndex(e => e.StorageKey).IsUnique();
        builder.Property(e => e.OriginalName).IsRequired().HasMaxLength(200);
        builder.Property(e => e.MimeType).IsRequired().HasMaxLength(100);
        builder.Property(e => e.Sha256).IsRequired().HasMaxLength(64).IsFixedLength();
        builder.HasIndex(e => e.OwnerId);
    }
}
