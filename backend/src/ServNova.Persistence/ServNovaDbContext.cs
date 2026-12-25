using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Catalog.Infrastructure;
using ServNova.Persistence.Conventions;
using ServNova.Platform;
using ServNova.Platform.Files;

namespace ServNova.Persistence;

/// <summary>
/// The one database context of the modular monolith (D51). Each module's tables are configured in
/// <c>Configurations/&lt;Module&gt;</c>, in the module's own PostgreSQL schema. Each module sees only its
/// own tables, through its interface (<see cref="IAccountsDb"/>, <see cref="ICatalogDb"/>, <see cref="IPlatformDb"/>, D64).
/// </summary>
public sealed class ServNovaDbContext(DbContextOptions<ServNovaDbContext> options) : DbContext(options), IAccountsDb, ICatalogDb, IPlatformDb, ServNova.Modules.Notifications.Infrastructure.INotificationsDb,
    ServNova.Modules.Matching.Infrastructure.IMatchingDb, ServNova.Modules.Transactions.Infrastructure.ITransactionsDb,
    ServNova.Modules.Payments.Infrastructure.IPaymentsDb
{
    public DbSet<Country> Countries => Set<Country>();

    public DbSet<Location> Locations => Set<Location>();

    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<SmsCode> SmsCodes => Set<SmsCode>();

    public DbSet<DeviceToken> DeviceTokens => Set<DeviceToken>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<UserPermission> UserPermissions => Set<UserPermission>();

    public DbSet<ProviderProfile> ProviderProfiles => Set<ProviderProfile>();

    public DbSet<CourierProfile> CourierProfiles => Set<CourierProfile>();

    public DbSet<Verification> Verifications => Set<Verification>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<AttributeDefinition> AttributeDefinitions => Set<AttributeDefinition>();

    public DbSet<ProviderService> ProviderServices => Set<ProviderService>();

    public DbSet<Offer> Offers => Set<Offer>();

    public DbSet<OfferItem> OfferItems => Set<OfferItem>();

    public DbSet<Slot> Slots => Set<Slot>();

    public DbSet<ServNova.Modules.Notifications.Domain.Notification> Notifications => Set<ServNova.Modules.Notifications.Domain.Notification>();

    public DbSet<ServNova.Modules.Matching.Domain.Order> Orders => Set<ServNova.Modules.Matching.Domain.Order>();

    public DbSet<ServNova.Modules.Matching.Domain.ServiceRequest> Requests => Set<ServNova.Modules.Matching.Domain.ServiceRequest>();

    public DbSet<ServNova.Modules.Matching.Domain.Proposal> Proposals => Set<ServNova.Modules.Matching.Domain.Proposal>();

    public DbSet<ServNova.Modules.Transactions.Domain.Prestation> Prestations => Set<ServNova.Modules.Transactions.Domain.Prestation>();

    public DbSet<ServNova.Modules.Transactions.Domain.Evidence> Evidence => Set<ServNova.Modules.Transactions.Domain.Evidence>();

    public DbSet<ServNova.Modules.Transactions.Domain.StatusHistoryEntry> StatusHistory => Set<ServNova.Modules.Transactions.Domain.StatusHistoryEntry>();
    public DbSet<ServNova.Modules.Transactions.Domain.Delivery> Deliveries => Set<ServNova.Modules.Transactions.Domain.Delivery>();

    public DbSet<ServNova.Modules.Transactions.Domain.CourierPosition> CourierPositions => Set<ServNova.Modules.Transactions.Domain.CourierPosition>();

    public DbSet<ServNova.Modules.Transactions.Domain.Message> Messages => Set<ServNova.Modules.Transactions.Domain.Message>();
    public DbSet<ServNova.Modules.Transactions.Domain.SupplementaryQuote> SupplementaryQuotes => Set<ServNova.Modules.Transactions.Domain.SupplementaryQuote>();

    public DbSet<ServNova.Modules.Payments.Domain.Payment> Payments => Set<ServNova.Modules.Payments.Domain.Payment>();

    public DbSet<ServNova.Modules.Payments.Domain.Commission> Commissions => Set<ServNova.Modules.Payments.Domain.Commission>();

    public DbSet<ServNova.Modules.Payments.Domain.Mandate> Mandates => Set<ServNova.Modules.Payments.Domain.Mandate>();

    public DbSet<ServNova.Modules.Payments.Domain.CollectionAttempt> Collections => Set<ServNova.Modules.Payments.Domain.CollectionAttempt>();

    public DbSet<ServNova.Modules.Payments.Domain.WebhookEvent> WebhookEvents => Set<ServNova.Modules.Payments.Domain.WebhookEvent>();

    public DbSet<ServNova.Modules.Payments.Domain.Dispute> Disputes => Set<ServNova.Modules.Payments.Domain.Dispute>();

    public DbSet<ServNova.Modules.Payments.Domain.DisputeEvidence> DisputeEvidence => Set<ServNova.Modules.Payments.Domain.DisputeEvidence>();

    public DbSet<ServNova.Modules.Payments.Domain.Review> Reviews => Set<ServNova.Modules.Payments.Domain.Review>();

    public DbSet<PlatformParameter> Parameters => Set<PlatformParameter>();

    public DbSet<StoredFile> Files => Set<StoredFile>();

    public DbSet<ServNova.Platform.Idempotency.IdempotencyRecord> IdempotencyRecords => Set<ServNova.Platform.Idempotency.IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ServNovaDbContext).Assembly);
        // Readable references (« CMD-2026-000123 », « SN-2026-000123 »), never reused.
        modelBuilder.HasSequence<long>("order_number", ServNova.SharedKernel.ModuleSchemas.Matching);
        modelBuilder.HasSequence<long>("prestation_number", ServNova.SharedKernel.ModuleSchemas.Transactions);
        modelBuilder.ApplySnakeCaseNames(); // after the configurations, so it renames what they declared
    }
}
