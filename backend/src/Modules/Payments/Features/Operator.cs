using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Notifications.Domain;
using ServNova.Modules.Payments.Domain;
using ServNova.Modules.Payments.Infrastructure;
using ServNova.Platform;
using ServNova.Platform.Scheduling;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Payments.Features;

/// <summary>
/// An operator callback (EP-058). <see cref="Reference"/> names the mandate (its operator reference) or the debit
/// (its idempotency key). Types: mandate.approved, mandate.refused, mandate.revoked, mandate.expired,
/// collection.succeeded, collection.failed.
/// </summary>
public sealed record OperatorEvent(string Id, string Type, string Reference, string? OperatorReference = null, string? Cause = null,
    long? Ceiling = null, DateTimeOffset? ExpiresAt = null);

public static class OperatorEventTypes
{
    public const string MandateApproved = "mandate.approved";
    public const string MandateRefused = "mandate.refused";
    public const string MandateRevoked = "mandate.revoked";
    public const string MandateExpired = "mandate.expired";
    public const string CollectionSucceeded = "collection.succeeded";
    public const string CollectionFailed = "collection.failed";
}

/// <summary>Applies an operator answer to the mandates, debits and commissions (state machine, section 5). A replay changes nothing.</summary>
public sealed class OperatorEvents(IPaymentsDb db, TimeProvider clock, PaymentMachine machine)
{
    public async Task<bool> ApplyAsync(MobileMoneyOperator @operator, OperatorEvent e, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Type.StartsWith("mandate.", StringComparison.Ordinal))
        {
            var mandate = await db.Mandates.SingleOrDefaultAsync(m => m.Operator == @operator && m.OperatorReference == e.Reference, cancellationToken);
            if (mandate is null)
                return false;
            var (changed, template, type) = e.Type switch
            {
                OperatorEventTypes.MandateApproved => (mandate.Approve(clock, e.Ceiling, e.ExpiresAt), "mandate.approved", NotificationType.MandatApprouve),
                OperatorEventTypes.MandateRefused => (mandate.End(clock, MandateStatus.Refuse), "mandate.refused", NotificationType.MandatRefuse),
                OperatorEventTypes.MandateRevoked => (mandate.End(clock, MandateStatus.Revoque), "mandate.ended", NotificationType.MandatRefuse),
                OperatorEventTypes.MandateExpired => (mandate.End(clock, MandateStatus.Expire), "mandate.ended", NotificationType.MandatRefuse),
                _ => (false, "", default),
            };
            if (changed)
                await machine.NotifyAsync(mandate.BeneficiaryId, type, template, "", null, null, null, cancellationToken);
            return changed;
        }

        if (e.Type.StartsWith("collection.", StringComparison.Ordinal))
        {
            var collection = await db.Collections.SingleOrDefaultAsync(c => c.IdempotencyKey == e.Reference, cancellationToken);
            if (collection is null)
                return false;
            var commission = await db.Commissions.SingleAsync(c => c.Id == collection.CommissionId, cancellationToken);
            switch (e.Type)
            {
                case OperatorEventTypes.CollectionSucceeded when collection.Succeed(clock, e.OperatorReference):
                    if (commission.Status == CommissionStatus.Due)
                        commission.Settle(clock);
                    await machine.NotifyAsync(commission.BeneficiaryId, NotificationType.CommissionReglee, "commission.settled", commission.PrestationReference,
                        commission.Total, commission.PrestationId, null, cancellationToken);
                    return true;
                case OperatorEventTypes.CollectionFailed when collection.Fail(clock, e.Cause, e.OperatorReference):
                    await machine.NotifyAsync(commission.BeneficiaryId, NotificationType.PrelevementEchoue, "collection.failed", commission.PrestationReference,
                        commission.Total, commission.PrestationId, collection.Cause, cancellationToken);
                    return true;
                default:
                    return false;
            }
        }

        return false;
    }
}

/// <summary>
/// EP-058: POST /webhooks/mobile-money/{operator}. The body is signed with HMAC-SHA256 and the shared key
/// (<c>Payments__WebhookSecret</c>), hex in the header <c>X-Signature</c>. A callback already received has no effect.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route(Policies.ApiBase + "/webhooks/mobile-money")]
public sealed partial class OperatorWebhookEndpoint(
    IPaymentsDb db, TimeProvider clock, OperatorEvents events, IOptions<PaymentsSettings> settings, IDatabaseErrors errors,
    ILogger<OperatorWebhookEndpoint> logger) : ControllerBase
{
    public const string SignatureHeader = "X-Signature";
    private const int MaxBodyBytes = 64 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [HttpPost("{operator}")]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Receive(string @operator, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<MobileMoneyOperator>(@operator, ignoreCase: true, out var op) || !Enum.IsDefined(op))
            throw new DomainException("NOT_FOUND");
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(cancellationToken);
        if (!SignatureIsValid(settings.Value.WebhookSecret, body, Request.Headers[SignatureHeader].ToString()))
        {
            // Not stored: anyone can send this; only a signed callback is kept (EvenementWebhook).
            LogRejected(op);
            throw new DomainException("SIGNATURE_INVALID");
        }

        OperatorEvent? e;
        try
        {
            e = JsonSerializer.Deserialize<OperatorEvent>(body, Json);
        }
        catch (JsonException)
        {
            e = null;
        }

        if (e is null || string.IsNullOrWhiteSpace(e.Id) || string.IsNullOrWhiteSpace(e.Type) || string.IsNullOrWhiteSpace(e.Reference))
            throw DomainException.Invalid("body");
        if (await db.WebhookEvents.AnyAsync(w => w.Operator == op && w.EventId == e.Id && w.SignatureValid, cancellationToken))
            return NoContent();

        var record = new WebhookEvent(clock, op, e.Id, signatureValid: true, body);
        db.WebhookEvents.Add(record);
        await events.ApplyAsync(op, e, cancellationToken);
        record.Processed(clock);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (errors.IsUniqueViolation(exception))
        {
            // The same callback, received twice at the same time: the other one applied it.
        }

        return NoContent();
    }

    public static string Sign(string secret, string body)
    {
        ArgumentNullException.ThrowIfNull(secret);
        ArgumentNullException.ThrowIfNull(body);
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body)));
    }

    private static bool SignatureIsValid(string? secret, string body, string signature)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(signature))
            return false;
        var expected = Encoding.ASCII.GetBytes(Sign(secret, body));
        var given = Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mobile Money callback from {Operator} refused: invalid signature")]
    private partial void LogRejected(MobileMoneyOperator @operator);
}

/// <summary>
/// Scheduled task « RelancerEncaissements » (section 7): a due commission whose beneficiary has an approved mandate
/// gets a debit; a failed debit is tried again after <c>intervalleRelance</c>, <c>nombreRelances</c> times; a debit
/// without answer is sent again with the same key.
/// </summary>
public sealed class CollectCommissionsTask(IPaymentsDb db, TimeProvider clock, IPlatformParameters parameters, IMobileMoneyGateway gateway) : IScheduledTask
{
    public string Name => "payments.collections";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var retries = await parameters.GetIntAsync(ParameterKeys.CollectionRetries, cancellationToken);
        var interval = TimeSpan.FromHours(await parameters.GetIntAsync(ParameterKeys.CollectionRetryHours, cancellationToken));
        var changed = 0;

        var due = await db.Commissions.Where(c => c.Status == CommissionStatus.Due).OrderBy(c => c.DueAt).Take(200).ToListAsync(cancellationToken);
        var beneficiaryIds = due.Select(c => c.BeneficiaryId).Distinct().ToList();
        var mandates = await db.Mandates.Where(m => beneficiaryIds.Contains(m.BeneficiaryId) && m.Status == MandateStatus.Approuve)
            .ToDictionaryAsync(m => m.BeneficiaryId, cancellationToken);
        var dueIds = due.Select(c => c.Id).ToList();
        var attempts = (await db.Collections.Where(c => dueIds.Contains(c.CommissionId)).ToListAsync(cancellationToken)).ToLookup(c => c.CommissionId);
        foreach (var commission in due)
        {
            if (!mandates.TryGetValue(commission.BeneficiaryId, out var mandate))
                continue;
            var tried = attempts[commission.Id].OrderBy(c => c.Attempt).ToList();
            var last = tried.LastOrDefault();
            if (last is null || (last.Status == CollectionStatus.Echoue && last.Attempt <= retries && last.ModifiedAt + interval <= now))
            {
                db.Collections.Add(new CollectionAttempt(clock, commission, mandate, (last?.Attempt ?? 0) + 1));
                changed++;
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        // Send the debits not sent yet, and again (same key) those left without answer.
        var limit = now - interval;
        var pending = await db.Collections.Where(c => c.Status == CollectionStatus.Initie && (c.SubmittedAt == null || c.SubmittedAt <= limit))
            .OrderBy(c => c.CreatedAt).Take(200).ToListAsync(cancellationToken);
        foreach (var collection in pending)
        {
            var mandate = await db.Mandates.SingleAsync(m => m.Id == collection.MandateId, cancellationToken);
            var commission = await db.Commissions.SingleAsync(c => c.Id == collection.CommissionId, cancellationToken);
            try
            {
                await gateway.SubmitCollectionAsync(mandate.Operator, mandate.OperatorReference!, collection.IdempotencyKey, commission.Total, cancellationToken);
                collection.Submitted(clock);
            }
            catch (DomainException exception) when (exception.Code == "OPERATOR_UNAVAILABLE")
            {
                // Tried again at the next run, with the same key.
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return changed;
    }
}

/// <summary>
/// The simulated operator's answers (V1, no money moves): pending mandates are approved (refused for a number ending
/// in 99), sent debits succeed (fail for a number ending in 98). Goes through <see cref="OperatorEvents"/>, like a callback.
/// </summary>
public sealed class SimulatedOperatorTask(IPaymentsDb db, OperatorEvents events) : IScheduledTask
{
    public string Name => "payments.simulated-operator";

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var changed = 0;
        var prefix = SimulatedMobileMoneyGateway.Prefix + "-";
        var mandates = await db.Mandates.Where(m => m.Status == MandateStatus.EnAttenteApprobation && m.OperatorReference != null && m.OperatorReference.StartsWith(prefix))
            .Take(200).ToListAsync(cancellationToken);
        foreach (var m in mandates)
        {
            var type = m.OperatorReference!.EndsWith(SimulatedMobileMoneyGateway.RefuseMark, StringComparison.Ordinal)
                ? OperatorEventTypes.MandateRefused
                : OperatorEventTypes.MandateApproved;
            if (await events.ApplyAsync(m.Operator, new OperatorEvent($"sim-{m.Id:N}", type, m.OperatorReference), cancellationToken))
                changed++;
        }

        var sent = await db.Collections.Where(c => c.Status == CollectionStatus.Initie && c.SubmittedAt != null).Take(200).ToListAsync(cancellationToken);
        foreach (var c in sent)
        {
            var mandate = await db.Mandates.SingleAsync(m => m.Id == c.MandateId, cancellationToken);
            if (mandate.OperatorReference is null || !mandate.OperatorReference.StartsWith(prefix, StringComparison.Ordinal))
                continue;
            var e = mandate.OperatorReference.EndsWith(SimulatedMobileMoneyGateway.FailMark, StringComparison.Ordinal)
                ? new OperatorEvent($"sim-{c.Id:N}", OperatorEventTypes.CollectionFailed, c.IdempotencyKey, $"SIM-{c.Id:N}", "solde insuffisant")
                : new OperatorEvent($"sim-{c.Id:N}", OperatorEventTypes.CollectionSucceeded, c.IdempotencyKey, $"SIM-{c.Id:N}");
            if (await events.ApplyAsync(mandate.Operator, e, cancellationToken))
                changed++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return changed;
    }
}
