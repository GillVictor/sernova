namespace ServNova.Modules.Accounts.Contracts;

/// <summary>The rating of a user from the reviews they received (schema providerSummary: null without a review).</summary>
public sealed record RatingSummary(decimal? Rating, int Count)
{
    public static readonly RatingSummary None = new(null, 0);
}

/// <summary>A published review, as the public sees it (EP-020): the author's display name, never a contact.</summary>
public sealed record PublicReview(Guid Id, int Rating, string? Comment, string? AuthorName, DateTimeOffset CreatedAt);

/// <summary>
/// The reviews a user received (lot 5, D76). Implemented by the Payments module, which owns the reviews; Accounts
/// only reads them for the profiles and the cards. Masked reviews are never counted nor shown.
/// </summary>
public interface IReviewDirectory
{
    Task<IReadOnlyDictionary<Guid, RatingSummary>> RatingsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>Newest first. <paramref name="offset"/> comes from the caller's cursor.</summary>
    Task<IReadOnlyList<PublicReview>> ReceivedAsync(Guid userId, int offset, int take, CancellationToken cancellationToken = default);
}

/// <summary>Sanctions decided outside Accounts (dispute decision « Suspension », D76).</summary>
public interface IAccountSanctions
{
    /// <summary>Suspends the account and revokes its sessions, as EP-080 does; logged with the actor. Saves by itself.</summary>
    Task SuspendAsync(Guid userId, Guid actorId, string reason, CancellationToken cancellationToken = default);
}
