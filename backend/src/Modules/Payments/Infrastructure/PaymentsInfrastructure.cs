using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Payments.Domain;
using ServNova.SharedKernel;

namespace ServNova.Modules.Payments.Infrastructure;

/// <summary>The tables of the Payments module (schema <c>payments</c>), as only this module sees them (D64).</summary>
public interface IPaymentsDb
{
    DbSet<Payment> Payments { get; }

    DbSet<Commission> Commissions { get; }

    DbSet<Mandate> Mandates { get; }

    DbSet<CollectionAttempt> Collections { get; }

    DbSet<WebhookEvent> WebhookEvents { get; }

    DbSet<Dispute> Disputes { get; }

    DbSet<DisputeEvidence> DisputeEvidence { get; }

    DbSet<Review> Reviews { get; }

    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// The Mobile Money operator, for the mandates and the debits of the commissions (D54). Answers come later, through
/// the operator's callbacks (EP-058). Throws <c>OPERATOR_UNAVAILABLE</c> when the operator cannot be reached.
/// </summary>
public interface IMobileMoneyGateway
{
    /// <summary>Asks the operator to have the number's owner approve a debit mandate; returns the operator's reference.</summary>
    Task<string> RequestMandateAsync(MobileMoneyOperator mobileOperator, string phone, Guid mandateId, CancellationToken cancellationToken = default);

    /// <summary>Asks for a debit. The same key sent twice is one debit for the operator.</summary>
    Task SubmitCollectionAsync(MobileMoneyOperator mobileOperator, string mandateReference, string idempotencyKey, Money amount, CancellationToken cancellationToken = default);
}

/// <summary>
/// V1 operator (EP-060 « opérateur simulé ») : no money moves. Its answers are given by
/// <see cref="Features.SimulatedOperatorTask"/>, through the same code as a real callback. For the demonstration, a
/// number ending in 99 has its mandate refused, and one ending in 98 has its debits fail (insufficient balance).
/// </summary>
public sealed class SimulatedMobileMoneyGateway : IMobileMoneyGateway
{
    public const string Prefix = "SIM";
    public const string RefuseMark = "-R";
    public const string FailMark = "-F";

    public Task<string> RequestMandateAsync(MobileMoneyOperator mobileOperator, string phone, Guid mandateId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(phone);
        var mark = phone.EndsWith("99", StringComparison.Ordinal) ? RefuseMark : phone.EndsWith("98", StringComparison.Ordinal) ? FailMark : "";
        return Task.FromResult(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Prefix}-{mobileOperator}-{mandateId:N}{mark}"));
    }

    public Task SubmitCollectionAsync(MobileMoneyOperator mobileOperator, string mandateReference, string idempotencyKey, Money amount, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

/// <summary>Configuration <c>Payments</c>: the operator (« Simulated » in V1) and the callbacks' signing key.</summary>
public sealed class PaymentsSettings
{
    /// <summary>« Simulated » (default): the simulated operator answers by itself.</summary>
    public string Operator { get; set; } = "Simulated";

    /// <summary>Shared HMAC-SHA256 key of the operator's callbacks (variable <c>Payments__WebhookSecret</c>). Unset: every callback is refused.</summary>
    public string? WebhookSecret { get; set; }

    public bool IsSimulated => string.Equals(Operator, "Simulated", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Phone numbers shown masked: « 06 ••• •• 41 » (dictionary « numeroMasque »).</summary>
public static partial class MobileNumbers
{
    [System.Text.RegularExpressions.GeneratedRegex(@"^\+[1-9][0-9]{6,14}$")]
    private static partial System.Text.RegularExpressions.Regex E164();

    /// <summary>Keeps the first two and the last two digits of the national number.</summary>
    public static string Mask(string phone)
    {
        ArgumentNullException.ThrowIfNull(phone);
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        var national = phone.StartsWith('+') && digits.Length > 9 ? digits[^9..] : digits;
        if (national.Length < 4)
            return "••";
        return $"{national[..2]} ••• •• {national[^2..]}";
    }

    /// <summary>A number in international form (+242...), spaces allowed.</summary>
    public static string? Normalize(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return null;
        var compact = string.Concat(phone.Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '.'));
        return E164().IsMatch(compact) ? compact : null;
    }
}

/// <summary>Amounts in the notifications: « 8 000 FCFA ».</summary>
public static class Amounts
{
    public static string Format(Money money)
    {
        var number = money.Amount.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', '\u202F');
        var unit = money.Currency is "XAF" or "XOF" ? "FCFA" : money.Currency;
        return $"{number} {unit}";
    }
}
