using ServNova.SharedKernel;

namespace ServNova.Modules.Transactions.Domain;

#pragma warning disable CA1707
/// <summary>StatutDevis (dictionary, D91): the life of a supplementary quote. Only « EnAttente » can still change.</summary>
public enum QuoteStatus { EnAttente, Accepte, Refuse, Retire, Caduc }
#pragma warning restore CA1707

/// <summary>
/// LigneDevis (dictionary, D91): a tool or a material to buy, its quantity and its unit price, in the smallest unit
/// of the currency of the terms it belongs to. Never changed once written.
/// </summary>
public sealed class QuoteLine
{
    public const int MaxDesignationLength = 120;
    public const int MaxQuantity = 999;
    public const long MaxUnitPrice = 1_000_000_000;

    private QuoteLine()
    {
    }

    public QuoteLine(int position, string? designation, int? quantity, long? unitPrice)
    {
        designation = designation?.Trim();
        if (string.IsNullOrEmpty(designation))
            throw DomainException.Invalid("quote.designation", FieldCodes.Required);
        if (designation.Length > MaxDesignationLength)
            throw DomainException.Invalid("quote.designation", FieldCodes.TooLong);
        if (quantity is not (>= 1 and <= MaxQuantity))
            throw DomainException.Invalid("quote.quantity", FieldCodes.OutOfRange);
        if (unitPrice is not (>= 1 and <= MaxUnitPrice))
            throw DomainException.Invalid("quote.unitPrice", FieldCodes.OutOfRange);
        Position = position;
        Designation = designation;
        Quantity = quantity.Value;
        UnitPrice = unitPrice.Value;
    }

    /// <summary>Order of the line in the quote, from 1.</summary>
    public int Position { get; private set; }

    public string Designation { get; private set; } = null!;

    public int Quantity { get; private set; }

    public long UnitPrice { get; private set; }

    public long Total => Quantity * UnitPrice;

    /// <summary>The same line for another owner: the terms keep their own copy of the proposal's quote.</summary>
    public QuoteLine Copy() => new(Position, Designation, Quantity, UnitPrice);
}

/// <summary>The rules shared by the quote of the terms (voies A and B) and the supplementary quotes (D91).</summary>
public static class QuoteRules
{
    public const int MaxLines = 30;

    public static long Total(IEnumerable<QuoteLine> lines) => lines.Sum(l => l.Total);

    /// <summary>
    /// The quote details a part of the price, so its total never exceeds it; the deposit pays for the listed articles,
    /// so it never exceeds their total. Without a quote, only the rules of the terms apply.
    /// </summary>
    public static void CheckTerms(IReadOnlyCollection<QuoteLine> lines, long price, long? deposit)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
            return;
        CheckCount(lines);
        var total = Total(lines);
        if (total > price)
            throw new DomainException("QUOTE_EXCEEDS_PRICE");
        if (deposit is { } d && d > total)
            throw new DomainException("DEPOSIT_EXCEEDS_QUOTE");
    }

    public static void CheckCount(IReadOnlyCollection<QuoteLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count > MaxLines)
            throw DomainException.Invalid("quote", FieldCodes.TooLong);
    }
}

/// <summary>
/// DevisComplementaire (dictionary, D91): articles that turn out to be needed once the prestation is agreed. The
/// frozen terms do not change: an accepted quote adds a payment of its own, on top of the agreed price. Without the
/// client's agreement it has no effect.
/// </summary>
public sealed class SupplementaryQuote : Entity
{
    public const int MaxReasonLength = 300;

    private readonly List<QuoteLine> _lines = [];

    private SupplementaryQuote()
    {
    }

    public SupplementaryQuote(TimeProvider clock, Guid prestationId, string currency, string? reason, IReadOnlyCollection<QuoteLine> lines)
        : base(clock)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
            throw DomainException.Invalid("quote", FieldCodes.Required);
        QuoteRules.CheckCount(lines);
        PrestationId = prestationId;
        Currency = currency;
        Reason = Text(reason, "reason") ?? throw DomainException.Invalid("reason", FieldCodes.Required);
        _lines.AddRange(lines);
        Status = QuoteStatus.EnAttente;
    }

    public Guid PrestationId { get; private set; }

    public string Currency { get; private set; } = null!;

    /// <summary>Why the provider needs these articles; the client reads it before answering.</summary>
    public string Reason { get; private set; } = null!;

    public IReadOnlyList<QuoteLine> Lines => _lines;

    public QuoteStatus Status { get; private set; }

    /// <summary>When it was accepted, refused, withdrawn or lapsed.</summary>
    public DateTimeOffset? DecidedAt { get; private set; }

    public string? RefusalReason { get; private set; }

    public int Version { get; private set; }

    public Money Total => new(QuoteRules.Total(_lines), Currency);

    public void Accept(TimeProvider clock) => Decide(clock, QuoteStatus.Accepte);

    public void Refuse(TimeProvider clock, string? reason)
    {
        var text = Text(reason, "reason");
        Decide(clock, QuoteStatus.Refuse);
        RefusalReason = text;
    }

    public void Withdraw(TimeProvider clock) => Decide(clock, QuoteStatus.Retire);

    /// <summary>System: the prestation is completed, contested or revoked before the client answered.</summary>
    public void Lapse(TimeProvider clock) => Decide(clock, QuoteStatus.Caduc);

    private void Decide(TimeProvider clock, QuoteStatus to)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (Status != QuoteStatus.EnAttente)
            throw new DomainException("QUOTE_NOT_PENDING");
        Status = to;
        DecidedAt = clock.GetUtcNow();
        Version++;
        Touch(clock);
    }

    private static string? Text(string? value, string field)
    {
        value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (value is { Length: > MaxReasonLength })
            throw DomainException.Invalid(field, FieldCodes.TooLong);
        return value;
    }
}
