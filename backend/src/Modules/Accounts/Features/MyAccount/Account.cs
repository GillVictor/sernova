using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Features.Auth;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.MyAccount;

/// <summary>EP-009: GET /users/me. The caller's own account only: there is no id in the path.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/users/me")]
public sealed class GetAccountEndpoint(IAccountsDb db, ICurrentUser current) : ControllerBase
{
    [HttpGet]
    public async Task<AccountView> Get(CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleAsync(u => u.Id == current.Id, cancellationToken);
        return await AccountQueries.ViewAsync(db, current, user, cancellationToken);
    }
}

internal static class AccountQueries
{
    public static async Task<AccountView> ViewAsync(IAccountsDb db, ICurrentUser current, User user, CancellationToken cancellationToken)
    {
        var provider = await db.ProviderProfiles.Where(p => p.Id == user.Id).Select(p => (ProfileStatus?)p.Status).SingleOrDefaultAsync(cancellationToken);
        var courier = await db.CourierProfiles.Where(p => p.Id == user.Id).Select(p => (ProfileStatus?)p.Status).SingleOrDefaultAsync(cancellationToken);
        var capacities = new List<Capacity> { Capacity.Client }; // D19, D61: derived, never stored
        if (provider == ProfileStatus.Actif)
            capacities.Add(Capacity.Prestataire);
        if (courier == ProfileStatus.Actif)
            capacities.Add(Capacity.Livreur);
        var permissions = (await current.GetPermissionsAsync(cancellationToken)).Order(StringComparer.Ordinal).ToList();
        return new AccountView(await UserView.OfAsync(db, user, cancellationToken), capacities, provider, courier, permissions);
    }
}

/// <summary>EP-010 body: PATCH semantics, an absent field is unchanged; <c>email: null</c> clears the address.</summary>
public sealed record UpdateAccountRequest(Patch<string?> DisplayName, Patch<string?> Language, Patch<string?> Email);

public sealed class UpdateAccountValidator : AbstractValidator<UpdateAccountRequest>
{
    public UpdateAccountValidator()
    {
        RuleFor(r => r).Must(r => r.DisplayName.IsSet || r.Language.IsSet || r.Email.IsSet).WithErrorCode(FieldCodes.Required).OverridePropertyName("body");
        When(r => r.DisplayName.IsSet, () => RuleFor(r => r.DisplayName.Value!).DisplayName().OverridePropertyName("displayName"));
        When(r => r.Language.IsSet, () => RuleFor(r => r.Language.Value!).Language().OverridePropertyName("language"));
        When(r => r.Email.IsSet, () => RuleFor(r => r.Email.Value).Email().OverridePropertyName("email"));
    }
}

/// <summary>EP-010: PATCH /users/me. The phone number does not change in V1. Logs the names of the changed fields only.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/users/me")]
public sealed class UpdateAccountEndpoint(IAccountsDb db, TimeProvider clock, ICurrentUser current, IActionLog actionLog) : ControllerBase
{
    [HttpPatch]
    public async Task<UserView> Patch(UpdateAccountRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await db.Users.SingleAsync(u => u.Id == current.Id, cancellationToken);
        var changed = new List<string>();
        if (request.DisplayName.IsSet && request.DisplayName.Value!.Trim() != user.DisplayName)
        {
            user.Rename(clock, request.DisplayName.Value.Trim());
            changed.Add("displayName");
        }

        if (request.Language.IsSet && request.Language.Value != user.Language)
        {
            user.ChangeLanguage(clock, request.Language.Value!);
            changed.Add("language");
        }

        if (request.Email.IsSet)
        {
            var email = AccountRules.NormalizeEmail(request.Email.Value);
            if (!string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase))
            {
                await AccountRules.EnsureEmailFreeAsync(db, email, user.Id, cancellationToken);
                user.ChangeEmail(clock, email);
                changed.Add("email");
            }
        }

        if (changed.Count > 0)
        {
            actionLog.Record(new ActionRecord(user.Id, "accounts.update_profile", "user", user.Id.ToString(),
                JsonSerializer.Serialize(new { fields = changed })));
            await db.SaveChangesAsync(cancellationToken);
        }

        return await UserView.OfAsync(db, user, cancellationToken);
    }
}

public sealed record PaymentPreferenceRequest(PaymentMode? PreferredPaymentMode);

public sealed class PaymentPreferenceValidator : AbstractValidator<PaymentPreferenceRequest>
{
    public PaymentPreferenceValidator() => RuleFor(r => r.PreferredPaymentMode).NotNull().IsInEnum();
}

/// <summary>EP-125: PATCH /users/me/payment-preference (D62). Only a preference: each payment keeps its planned and actual mode.</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/users/me/payment-preference")]
public sealed class PaymentPreferenceEndpoint(IAccountsDb db, TimeProvider clock, ICurrentUser current) : ControllerBase
{
    [HttpPatch]
    public async Task<UserView> Patch(PaymentPreferenceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await db.Users.SingleAsync(u => u.Id == current.Id, cancellationToken);
        user.PreferPaymentMode(clock, request.PreferredPaymentMode!.Value);
        await db.SaveChangesAsync(cancellationToken);
        return await UserView.OfAsync(db, user, cancellationToken);
    }
}
