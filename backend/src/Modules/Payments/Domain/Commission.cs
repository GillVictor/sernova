using ServNova.Modules.Accounts.Domain;
using ServNova.SharedKernel;

namespace ServNova.Modules.Payments.Domain;

#pragma warning disable CA1707
/// <summary>StatutCommission (dictionary; D54).</summary>
public enum CommissionStatus { Exoneree, Due, Reglee }

/// <summary>StatutMandat (dictionary; D54). « NonDemande » is the state of a beneficiary who has no mandate row.</summary>
public enum MandateStatus { NonDemande, EnAttenteApprobation, Approuve, Refuse, Revoque, Expire }

/// <summary>StatutEncaissement (dictionary).</summary>
public enum CollectionStatus { Initie, Reussi, Echoue }
#pragma warning restore CA1707

/// <summary>
/// Commission (dictionary; D54; state machine, section 5): born when a payment is confirmed, on the beneficiary's
/// part. <c>montant = floor(base × taux / 100)</c>, computed on whole numbers only. The first
/// <c>nombreExonerations</c> confirmed operations of a beneficiary are exempted.
/// </summary>
public sealed class Commission : Entity
{
    private Commission()
    {
    }

    private Commission(TimeProvider clock, Payment payment, int rank, int exemptions)
        : base(clock)
    {
        PaymentId = payment.Id;
        PrestationId = payment.PrestationId;
        PrestationReference = payment.PrestationReference;
        BeneficiaryId = payment.BeneficiaryId;
        Base = payment.Amount;
        Currency = payment.Currency;
        Rate = payment.CommissionRate;
        Amount = Compute(payment.Amount, payment.CommissionRate);
        Rank = rank;
        if (rank <= exemptions)
        {
            Status = CommissionStatus.Exoneree;
        }
        else if (Amount == 0)
        {
            // Nothing to collect (a tiny amount rounded down): settled at once, so that it never blocks.
            Status = CommissionStatus.Reglee;
            SettledAt = clock.GetUtcNow();
        }
        else
        {
            Status = CommissionStatus.Due;
            DueAt = clock.GetUtcNow();
        }
    }

    /// <summary>The confirmed payment (one commission per payment).</summary>
    public Guid PaymentId { get; private set; }

    public Guid PrestationId { get; private set; }

    public string PrestationReference { get; private set; } = null!;

    /// <summary>Who owes it: the beneficiary of the payment.</summary>
    public Guid BeneficiaryId { get; private set; }

    /// <summary>The beneficiary's part (the payment's amount).</summary>
    public long Base { get; private set; }

    public string Currency { get; private set; } = null!;

    /// <summary>Percent, as frozen in the terms (5 in V1).</summary>
    public decimal Rate { get; private set; }

    public long Amount { get; private set; }

    /// <summary>Rank of the confirmed operation for this beneficiary (1, 2, 3...): ranks up to nombreExonerations are exempted.</summary>
    public int Rank { get; private set; }

    public CommissionStatus Status { get; private set; }

    /// <summary>exigibleLe: when it became due (required if Due).</summary>
    public DateTimeOffset? DueAt { get; private set; }

    public DateTimeOffset? SettledAt { get; private set; }

    public Money Total => new(Amount, Currency);

    public Money BaseAmount => new(Base, Currency);

    /// <summary>The commission of the <paramref name="rank"/>-th confirmed payment of its beneficiary.</summary>
    public static Commission For(TimeProvider clock, Payment payment, int rank, int exemptions)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (payment.Status != PaymentStatus.Confirme)
            throw new InvalidOperationException("A commission is computed on a confirmed payment only.");
        ArgumentOutOfRangeException.ThrowIfLessThan(rank, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(exemptions);
        return new Commission(clock, payment, rank, exemptions);
    }

    /// <summary>
    /// floor(base × rate / 100) without any floating point: the rate (two decimals at most, Décimal(5,2)) becomes
    /// a whole number of hundredths of a percent.
    /// </summary>
    public static long Compute(long baseAmount, decimal rate)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(baseAmount);
        CheckRate(rate);
        var hundredths = decimal.ToInt64(rate * 100m);
        return checked(baseAmount * hundredths) / 10_000;
    }

    public static void CheckRate(decimal rate)
    {
        if (rate < 0 || rate > 100 || decimal.Round(rate, 2) != rate)
            throw new ArgumentOutOfRangeException(nameof(rate), "A commission rate is a percent between 0 and 100 with two decimals at most.");
    }

    /// <summary>Due to Reglee: a collection succeeded.</summary>
    public void Settle(TimeProvider clock)
    {
        if (Status != CommissionStatus.Due)
            throw new DomainException("INVALID_TRANSITION");
        Status = CommissionStatus.Reglee;
        SettledAt = clock.GetUtcNow();
        Touch(clock);
    }
}

/// <summary>
/// MandatPrelevement (dictionary; D54): the beneficiary allows the operator to debit the commissions. One mandate
/// at most is pending or approved per beneficiary. The number is stored masked only.
/// </summary>
public sealed class Mandate : Entity
{
    public const int MaxMaskedNumberLength = 20;
    public const int MaxReferenceLength = 100;

    private Mandate()
    {
    }

    public Mandate(TimeProvider clock, Guid beneficiaryId, MobileMoneyOperator @operator, string maskedNumber)
        : base(clock)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(maskedNumber);
        BeneficiaryId = beneficiaryId;
        Operator = @operator;
        MaskedNumber = maskedNumber.Length > MaxMaskedNumberLength ? maskedNumber[..MaxMaskedNumberLength] : maskedNumber;
        Status = MandateStatus.EnAttenteApprobation;
        RequestedAt = clock.GetUtcNow();
    }

    public Guid BeneficiaryId { get; private set; }

    public MobileMoneyOperator Operator { get; private set; }

    /// <summary>numeroMasque: « 06 ••• •• 41 », never the whole number.</summary>
    public string MaskedNumber { get; private set; } = null!;

    /// <summary>The operator's reference of the mandate (unique with the operator).</summary>
    public string? OperatorReference { get; private set; }

    public MandateStatus Status { get; private set; }

    /// <summary>Ceiling of a debit, if the operator gives one.</summary>
    public long? Ceiling { get; private set; }

    public DateTimeOffset? RequestedAt { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }

    public bool IsActive => Status is MandateStatus.EnAttenteApprobation or MandateStatus.Approuve;

    /// <summary>The operator received the request (its reference identifies the mandate in its callbacks).</summary>
    public void Submitted(TimeProvider clock, string operatorReference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operatorReference);
        if (operatorReference.Length > MaxReferenceLength)
            throw new ArgumentOutOfRangeException(nameof(operatorReference));
        OperatorReference = operatorReference;
        Touch(clock);
    }

    /// <summary>EnAttenteApprobation to Approuve (operator callback). False if the callback changes nothing.</summary>
    public bool Approve(TimeProvider clock, long? ceiling, DateTimeOffset? expiresAt)
    {
        if (Status != MandateStatus.EnAttenteApprobation)
            return false;
        Status = MandateStatus.Approuve;
        ApprovedAt = clock.GetUtcNow();
        Ceiling = ceiling;
        ExpiresAt = expiresAt;
        Touch(clock);
        return true;
    }

    /// <summary>To Refuse (pending), Revoque or Expire (approved). False if the callback changes nothing.</summary>
    public bool End(TimeProvider clock, MandateStatus to)
    {
        var allowed = to switch
        {
            MandateStatus.Refuse => Status == MandateStatus.EnAttenteApprobation,
            MandateStatus.Revoque or MandateStatus.Expire => Status is MandateStatus.Approuve or MandateStatus.EnAttenteApprobation,
            _ => false,
        };
        if (!allowed)
            return false;
        Status = to;
        Touch(clock);
        return true;
    }
}

/// <summary>
/// TransactionEncaissement (dictionary): one attempt to debit a due commission through an approved mandate. The
/// idempotency key is sent to the operator; an uncertain answer is sent again with the same key, so a commission is
/// never debited twice (one success at most per commission, partial unique index).
/// </summary>
public sealed class CollectionAttempt : Entity
{
    public const int MaxKeyLength = 64;
    public const int MaxCauseLength = 100;

    private CollectionAttempt()
    {
    }

    public CollectionAttempt(TimeProvider clock, Commission commission, Mandate mandate, int attempt)
        : base(clock)
    {
        ArgumentNullException.ThrowIfNull(commission);
        ArgumentNullException.ThrowIfNull(mandate);
        if (mandate.Status != MandateStatus.Approuve)
            throw new InvalidOperationException("A collection needs an approved mandate.");
        ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);
        CommissionId = commission.Id;
        MandateId = mandate.Id;
        Attempt = attempt;
        IdempotencyKey = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"com-{commission.Id:N}-{attempt}");
        Status = CollectionStatus.Initie;
    }

    public Guid CommissionId { get; private set; }

    public Guid MandateId { get; private set; }

    public string IdempotencyKey { get; private set; } = null!;

    /// <summary>1 to nombreRelances + 1.</summary>
    public int Attempt { get; private set; }

    public CollectionStatus Status { get; private set; }

    /// <summary>Required if Echoue: « solde insuffisant », « mandat invalide », « erreur technique ».</summary>
    public string? Cause { get; private set; }

    public string? OperatorReference { get; private set; }

    /// <summary>Last time the request was sent to the operator (null: not sent yet).</summary>
    public DateTimeOffset? SubmittedAt { get; private set; }

    public void Submitted(TimeProvider clock)
    {
        SubmittedAt = clock.GetUtcNow();
        Touch(clock);
    }

    /// <summary>Initie to Reussi. False if the callback changes nothing (a replay).</summary>
    public bool Succeed(TimeProvider clock, string? operatorReference)
    {
        if (Status != CollectionStatus.Initie)
            return false;
        Status = CollectionStatus.Reussi;
        OperatorReference = Trim(operatorReference, Mandate.MaxReferenceLength);
        Touch(clock);
        return true;
    }

    /// <summary>Initie to Echoue, with the cause. False if the callback changes nothing.</summary>
    public bool Fail(TimeProvider clock, string? cause, string? operatorReference)
    {
        if (Status != CollectionStatus.Initie)
            return false;
        Status = CollectionStatus.Echoue;
        Cause = Trim(string.IsNullOrWhiteSpace(cause) ? "erreur technique" : cause, MaxCauseLength);
        OperatorReference = Trim(operatorReference, Mandate.MaxReferenceLength);
        Touch(clock);
        return true;
    }

    private static string? Trim(string? value, int max) =>
        value is null ? null : value.Length > max ? value[..max] : value;
}

/// <summary>EvenementWebhook (dictionary, technical table): each operator callback, so that a replay has no effect.</summary>
public sealed class WebhookEvent : Entity
{
    public const int MaxEventIdLength = 100;

    private WebhookEvent()
    {
    }

    public WebhookEvent(TimeProvider clock, MobileMoneyOperator @operator, string eventId, bool signatureValid, string payload)
        : base(clock)
    {
        Operator = @operator;
        EventId = eventId.Length > MaxEventIdLength ? eventId[..MaxEventIdLength] : eventId;
        SignatureValid = signatureValid;
        Payload = payload;
        ReceivedAt = clock.GetUtcNow();
    }

    public MobileMoneyOperator Operator { get; private set; }

    /// <summary>idEvenementFournisseur: unique per operator among the valid callbacks.</summary>
    public string EventId { get; private set; } = null!;

    public bool SignatureValid { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    /// <summary>The body as received (it holds no phone number: the operator names the mandate by its reference).</summary>
    public string Payload { get; private set; } = null!;

    public void Processed(TimeProvider clock) => ProcessedAt = clock.GetUtcNow();
}
