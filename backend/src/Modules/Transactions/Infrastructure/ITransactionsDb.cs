using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ServNova.Modules.Transactions.Domain;

namespace ServNova.Modules.Transactions.Infrastructure;

/// <summary>The tables of the Transactions module (schema <c>transactions</c>), as only this module sees them (D64).</summary>
public interface ITransactionsDb
{
    DbSet<Prestation> Prestations { get; }

    DbSet<Evidence> Evidence { get; }

    DbSet<StatusHistoryEntry> StatusHistory { get; }

    DbSet<Delivery> Deliveries { get; }

    DbSet<CourierPosition> CourierPositions { get; }

    DbSet<Message> Messages { get; }
    DbSet<SupplementaryQuote> SupplementaryQuotes { get; }

    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
