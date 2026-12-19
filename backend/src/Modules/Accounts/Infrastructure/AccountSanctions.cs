using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Contracts;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Infrastructure;

/// <summary>Until the reviews exist (Payments module): nobody is rated.</summary>
public sealed class NoReviews : IReviewDirectory
{
    public Task<IReadOnlyDictionary<Guid, RatingSummary>> RatingsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, RatingSummary>>(new Dictionary<Guid, RatingSummary>());

    public Task<IReadOnlyList<PublicReview>> ReceivedAsync(Guid userId, int offset, int take, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PublicReview>>([]);
}

public sealed class AccountSanctions(IAccountsDb db, TimeProvider clock, TokenService tokens, AccountCache cache, IActionLog actionLog) : IAccountSanctions
{
    public async Task SuspendAsync(Guid userId, Guid actorId, string reason, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (user.Status == AccountStatus.Suspendu)
            return;
        user.Suspend(clock);
        await tokens.RevokeAllAsync(user.Id, cancellationToken);
        actionLog.Record(new ActionRecord(actorId, "users.suspend", "user", user.Id.ToString(),
            JsonSerializer.Serialize(new { reason, source = "dispute" })));
        await db.SaveChangesAsync(cancellationToken);
        cache.Invalidate(user.Id);
    }
}
