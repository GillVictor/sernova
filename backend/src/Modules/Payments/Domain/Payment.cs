using ServNova.Modules.Accounts.Domain;
using ServNova.SharedKernel;

namespace ServNova.Modules.Payments.Domain;

#pragma warning disable CA1707
/// <summary>StatutPaiement (dictionary; D53): « Conteste » is the beneficiary's « rien reçu ».</summary>
public enum PaymentStatus { Attendu, Declare, Confirme, Conteste }

/// <summary>NaturePaiement (dictionary).</summary>
public enum PaymentNature { Acompte, Solde, FraisLivraison, Complement }
#pragma warning restore CA1707

/// <summary>A transition of a payment the machine accepted, for the history and the notifications.</summary>
public sealed record PaymentTransition(PaymentStatus? From, PaymentStatus To);

/// <summary>
/// Paiement (dictionary; state machine, section 4). The client pays the beneficiary directly (cash or Mobile Money,
/// D53): the platform holds, reserves and refunds nothing. It only records what the client declares and what the
/// beneficiary confirms; no payment is confirmed without the beneficiary.
/// </summary>
public sealed class Payment : Entity
{
    public const int MaxReferenceLength = 20;

    private Payment()
    {
    }

    public Payment(TimeProvider clock, Guid prestationId, string prestationReference, Guid clientId, Guid beneficiaryId, PaymentNature nature,
        Money amount, decimal commissionRate, Guid? quoteId = null)
        : base(clock)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prestationReference);
        if (amount.Amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "A payment is for a positive amount.");
        if (clientId == beneficiaryId)
            throw new DomainException("FORBIDDEN");
        if (nature == PaymentNature.Complement != quoteId.HasValue)
            throw new ArgumentException("A supplement, and only a supplement, names its quote.", nameof(quoteId));
        Commission.CheckRate(commissionRate);
        PrestationId = prestationId;
        PrestationReference = prestationReference;
        ClientId = clientId;
        BeneficiaryId = beneficiaryId;
        Nature = nature;
        QuoteId = quoteId;
        Amount = amount.Amount;
        Currency = amount.Currency;
        CommissionRate = commissionRate;
        Status = PaymentStatus.Attendu;
    }

    public Guid PrestationId { get; private set; }

    /// <summary>« SN-2026-000123 », copied for the notifications and the commission list.</summary>
    public string PrestationReference { get; private set; } = null!;

    /// <summary>Who pays (the client of the prestation).</summary>
    public Guid ClientId { get; private set; }

    /// <summary>Who receives the money and confirms it (provider, or courier for the delivery fee).</summary>
    public Guid BeneficiaryId { get; private set; }

    public PaymentNature Nature { get; private set; }

    /// <summary>The supplementary quote that a « Complement » settles (D91); null for the other natures.</summary>
    public Guid? QuoteId { get; private set; }

    public long Amount { get; private set; }

    public string Currency { get; private set; } = null!;

    /// <summary>ConditionsFigees.tauxCommission, copied so that the commission uses the rate agreed.</summary>
    public decimal CommissionRate { get; private set; }

    public PaymentStatus Status { get; private set; }

    /// <summary>modeEffectif: required from « Declare ».</summary>
    public PaymentMode? Mode { get; private set; }

    /// <summary>The Mobile Money operator the client used (Mobile Money only).</summary>
    public MobileMoneyOperator? Operator { get; private set; }

    public DateTimeOffset? DeclaredAt { get; private set; }

    public DateTimeOffset? ConfirmedAt { get; private set; }

    public DateTimeOffset? NotReceivedAt { get; private set; }

    public int Version { get; private set; }

    public Money Total => new(Amount, Currency);

    /// <summary>Attendu or Conteste to Declare (EP-056): the client says how they paid.</summary>
    public PaymentTransition Declare(TimeProvider clock, Guid actorId, PaymentMode? mode, MobileMoneyOperator? @operator)
    {
        if (actorId != ClientId)
            throw new DomainException("FORBIDDEN");
        if (Status is not (PaymentStatus.Attendu or PaymentStatus.Conteste))
            throw new DomainException("PAYMENT_NOT_ALLOWED_STATE");
        if (mode is null)
            throw DomainException.Invalid("mode", FieldCodes.Required);
        if (mode == PaymentMode.MobileMoney && @operator is null)
            throw DomainException.Invalid("operator", FieldCodes.Required);
        if (mode == PaymentMode.Especes && @operator is not null)
            throw DomainException.Invalid("operator", FieldCodes.NotAllowed);
        Mode = mode;
        Operator = @operator;
        DeclaredAt = clock.GetUtcNow();
        return Move(clock, PaymentStatus.Declare);
    }

    /// <summary>Declare to Confirme (EP-057): the beneficiary only, once the money has arrived.</summary>
    public PaymentTransition Confirm(TimeProvider clock, Guid actorId)
    {
        ExpectBeneficiaryOnDeclared(actorId);
        ConfirmedAt = clock.GetUtcNow();
        return Move(clock, PaymentStatus.Confirme);
    }

    /// <summary>Declare to Conteste (EP-121): the beneficiary received nothing; the client may declare again.</summary>
    public PaymentTransition ReportNotReceived(TimeProvider clock, Guid actorId)
    {
        ExpectBeneficiaryOnDeclared(actorId);
        NotReceivedAt = clock.GetUtcNow();
        return Move(clock, PaymentStatus.Conteste);
    }

    private void ExpectBeneficiaryOnDeclared(Guid actorId)
    {
        if (actorId != BeneficiaryId)
            throw new DomainException("NOT_BENEFICIARY");
        if (Status != PaymentStatus.Declare)
            throw new DomainException("PAYMENT_NOT_ALLOWED_STATE");
    }

    private PaymentTransition Move(TimeProvider clock, PaymentStatus to)
    {
        var from = Status;
        Status = to;
        Version++;
        Touch(clock);
        return new PaymentTransition(from, to);
    }
}
