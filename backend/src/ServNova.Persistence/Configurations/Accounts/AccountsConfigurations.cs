using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServNova.Modules.Accounts.Domain;
using ServNova.Persistence.Conventions;
using ServNova.SharedKernel;

namespace ServNova.Persistence.Configurations.Accounts;

// Names and types: docs/reference/naming.md (S1-T2 to S1-T8) and the data dictionary.

public sealed class CountryConfiguration : IEntityTypeConfiguration<Country>
{
    public void Configure(EntityTypeBuilder<Country> builder)
    {
        builder.ToTable("countries", ModuleSchemas.Accounts);
        builder.Key();
        builder.Property(e => e.Code).IsRequired().HasMaxLength(2).IsFixedLength();
        builder.HasIndex(e => e.Code).IsUnique();
        builder.Property(e => e.Name).IsRequired().HasMaxLength(80);
        builder.Property(e => e.Currency).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.Property(e => e.PhonePrefix).IsRequired().HasMaxLength(5);
        builder.Property(e => e.Active).HasDefaultValue(true);
    }
}

public sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> builder)
    {
        builder.ToTable("locations", ModuleSchemas.Accounts, t =>
        {
            t.HasCheckConstraint("ck_locations_latitude", "latitude BETWEEN -90 AND 90");
            t.HasCheckConstraint("ck_locations_longitude", "longitude BETWEEN -180 AND 180");
        });
        builder.Key();
        builder.HasOne(e => e.Country).WithMany().HasForeignKey(e => e.CountryId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(e => e.City).IsRequired().HasMaxLength(Location.MaxNameLength);
        builder.Property(e => e.District).HasMaxLength(Location.MaxNameLength);
        builder.Property(e => e.Latitude).HasPrecision(9, 6);
        builder.Property(e => e.Longitude).HasPrecision(9, 6);
        builder.Property(e => e.CityKeyValue).HasColumnName("city_key").IsRequired().HasMaxLength(Location.MaxNameLength);
        builder.Property(e => e.DistrictKey).HasMaxLength(Location.MaxNameLength);
        // One (country, city, district) whatever the spelling; an empty district counts as a value (OP-46).
        builder.HasIndex(e => new { e.CountryId, e.CityKeyValue, e.DistrictKey }).IsUnique().AreNullsDistinct(false);
    }
}

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", ModuleSchemas.Accounts);
        builder.Key();
        builder.Property(e => e.Phone).IsRequired().HasMaxLength(16);
        builder.HasIndex(e => e.Phone).IsUnique();
        builder.Property(e => e.Email).HasMaxLength(User.MaxEmailLength);
        builder.Property(e => e.DisplayName).IsRequired().HasMaxLength(User.MaxDisplayNameLength);
        builder.Property(e => e.Language).IsRequired().HasMaxLength(2).IsFixedLength().HasDefaultValue("fr");
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.PasswordHash).IsRequired().HasMaxLength(255);
        builder.Property(e => e.PhoneVerified).HasDefaultValue(false);
        builder.Property(e => e.EmailVerified).HasDefaultValue(false);
        builder.HasOne<Country>().WithMany().HasForeignKey(e => e.CountryId).OnDelete(DeleteBehavior.Restrict);
        builder.AsText(e => e.PreferredPaymentMode, "preferred_payment_mode");
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens", ModuleSchemas.Accounts);
        builder.Key();
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(e => e.TokenHash).IsRequired().HasMaxLength(64).IsFixedLength();
        builder.HasIndex(e => e.TokenHash).IsUnique();
        builder.HasIndex(e => e.FamilyId);
        builder.Property(e => e.Device).HasMaxLength(100);
        builder.Property(e => e.RevokedAt).IsConcurrencyToken(); // two rotations of one token: one wins (D47)
    }
}

public sealed class SmsCodeConfiguration : IEntityTypeConfiguration<SmsCode>
{
    public void Configure(EntityTypeBuilder<SmsCode> builder)
    {
        builder.ToTable("sms_codes", ModuleSchemas.Accounts);
        builder.Key();
        builder.Property(e => e.Phone).IsRequired().HasMaxLength(16);
        builder.AsText(e => e.Purpose, "purpose");
        builder.Property(e => e.CodeHash).IsRequired().HasMaxLength(64).IsFixedLength();
        builder.HasIndex(e => new { e.Phone, e.Purpose, e.CreatedAt });
    }
}

public sealed class DeviceTokenConfiguration : IEntityTypeConfiguration<DeviceToken>
{
    public void Configure(EntityTypeBuilder<DeviceToken> builder)
    {
        builder.ToTable("device_tokens", ModuleSchemas.Accounts);
        builder.Key();
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(e => e.FcmToken).IsRequired().HasMaxLength(DeviceToken.MaxTokenLength);
        builder.HasIndex(e => e.FcmToken).IsUnique();
        builder.AsText(e => e.Platform, "platform");
    }
}

public sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("permissions", ModuleSchemas.Accounts);
        builder.Key();
        builder.Property(e => e.Code).IsRequired().HasMaxLength(50);
        builder.HasIndex(e => e.Code).IsUnique();
        builder.Property(e => e.Description).IsRequired().HasMaxLength(200);
    }
}

public sealed class UserPermissionConfiguration : IEntityTypeConfiguration<UserPermission>
{
    public void Configure(EntityTypeBuilder<UserPermission> builder)
    {
        builder.ToTable("user_permissions", ModuleSchemas.Accounts);
        builder.HasKey(e => new { e.UserId, e.PermissionId });
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(e => e.Permission).WithMany().HasForeignKey(e => e.PermissionId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ProviderProfileConfiguration : IEntityTypeConfiguration<ProviderProfile>
{
    public void Configure(EntityTypeBuilder<ProviderProfile> builder)
    {
        builder.ToTable("provider_profiles", ModuleSchemas.Accounts, t =>
            t.HasCheckConstraint("ck_provider_profiles_radius", "(coverage_mode = 'Rayon') = (radius_km IS NOT NULL)"));
        builder.Key();
        builder.HasOne<User>().WithOne().HasForeignKey<ProviderProfile>(e => e.Id).OnDelete(DeleteBehavior.Restrict);
        builder.Ignore(e => e.UserId);
        builder.Ignore(e => e.ActiveLocationId);
        builder.Property(e => e.BusinessName).IsRequired().HasMaxLength(ProviderProfile.MaxBusinessNameLength);
        builder.Property(e => e.Description).HasMaxLength(ProviderProfile.MaxDescriptionLength);
        builder.AsText(e => e.Level, "level");
        builder.Property(e => e.PortfolioUrl).HasMaxLength(ProviderProfile.MaxUrlLength);
        builder.Property(e => e.VideoUrl).HasMaxLength(ProviderProfile.MaxUrlLength);
        builder.HasOne<Location>().WithMany().HasForeignKey(e => e.WorkLocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(e => e.HomeLocationId).OnDelete(DeleteBehavior.Restrict);
        builder.AsText(e => e.ActiveLocation, "active_location");
        builder.AsText(e => e.CoverageMode, "coverage_mode");
        builder.Property(e => e.WorkLandmark).HasMaxLength(ProviderProfile.MaxLandmarkLength);
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.MobileMoneyNumber).HasMaxLength(16);
        builder.AsText(e => e.MobileMoneyOperator, "mobile_money_operator");
        builder.HasMany(e => e.Services).WithOne().HasForeignKey(s => s.ProviderId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Services).HasField("_services").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class ProviderServiceConfiguration : IEntityTypeConfiguration<ProviderService>
{
    public void Configure(EntityTypeBuilder<ProviderService> builder)
    {
        // The category lives in the Catalog module: no foreign key across modules, the handler checks it.
        builder.ToTable("provider_services", ModuleSchemas.Accounts);
        builder.HasKey(e => new { e.ProviderId, e.CategoryId });
    }
}

public sealed class CourierProfileConfiguration : IEntityTypeConfiguration<CourierProfile>
{
    public void Configure(EntityTypeBuilder<CourierProfile> builder)
    {
        builder.ToTable("courier_profiles", ModuleSchemas.Accounts, t =>
            t.HasCheckConstraint("ck_courier_profiles_radius", "(coverage_mode = 'Rayon') = (radius_km IS NOT NULL)"));
        builder.Key();
        builder.HasOne<User>().WithOne().HasForeignKey<CourierProfile>(e => e.Id).OnDelete(DeleteBehavior.Restrict);
        builder.Ignore(e => e.UserId);
        builder.HasOne<Location>().WithMany().HasForeignKey(e => e.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.AsText(e => e.CoverageMode, "coverage_mode");
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.MobileMoneyNumber).HasMaxLength(16);
        builder.AsText(e => e.MobileMoneyOperator, "mobile_money_operator");
    }
}

public sealed class VerificationConfiguration : IEntityTypeConfiguration<Verification>
{
    public void Configure(EntityTypeBuilder<Verification> builder)
    {
        builder.ToTable("verifications", ModuleSchemas.Accounts);
        builder.Key();
        builder.HasOne<ProviderProfile>().WithMany().HasForeignKey(e => e.ProviderId).OnDelete(DeleteBehavior.Cascade);
        builder.AsText(e => e.Type, "type");
        builder.AsText(e => e.Status, "status");
        builder.Property(e => e.RejectionReason).HasMaxLength(Verification.MaxReasonLength);
        builder.Ignore(e => e.GrantedLevel);
        builder.HasIndex(e => new { e.Status, e.CreatedAt });
    }
}
