using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ServNova.Modules.Matching.Domain;

namespace ServNova.Modules.Matching.Infrastructure;

/// <summary>The tables of the Matching module (schema <c>matching</c>), as only this module sees them (D64).</summary>
public interface IMatchingDb
{
    DbSet<Order> Orders { get; }

    DbSet<ServiceRequest> Requests { get; }

    DbSet<Proposal> Proposals { get; }

    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
