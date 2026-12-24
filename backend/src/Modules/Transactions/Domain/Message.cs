using ServNova.SharedKernel;

namespace ServNova.Modules.Transactions.Domain;

/// <summary>
/// Message (dictionary; D89): what one party of a prestation wrote to the other. It is kept as evidence in case of a
/// dispute, so it is never edited nor removed: only <see cref="ReadAt"/> is set, once (enforced by a database trigger).
/// </summary>
public sealed class Message : Entity
{
    public const int MaxTextLength = 1000;

    private Message()
    {
    }

    public Message(TimeProvider clock, Guid prestationId, Guid authorId, string? text)
        : base(clock)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length == 0)
            throw DomainException.Invalid("text", FieldCodes.Required);
        if (text.Length > MaxTextLength)
            throw DomainException.Invalid("text", FieldCodes.TooLong);
        PrestationId = prestationId;
        AuthorId = authorId;
        Text = text;
    }

    public Guid PrestationId { get; private set; }

    public Guid AuthorId { get; private set; }

    public string Text { get; private set; } = null!;

    /// <summary>When the other party read it.</summary>
    public DateTimeOffset? ReadAt { get; private set; }
}
