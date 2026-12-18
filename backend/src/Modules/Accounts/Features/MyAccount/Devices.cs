using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Accounts.Features.MyAccount;

public sealed record RegisterDeviceRequest(string FcmToken, DevicePlatform? Platform);

public sealed class RegisterDeviceValidator : AbstractValidator<RegisterDeviceRequest>
{
    public RegisterDeviceValidator()
    {
        RuleFor(r => r.FcmToken).NotEmpty().MaximumLength(DeviceToken.MaxTokenLength);
        RuleFor(r => r.Platform).NotNull().IsInEnum();
    }
}

/// <summary>
/// EP-012: PUT /users/me/devices. A token is unique: a known token moves to the caller (the device changed
/// hands). At most 10 devices per user, the least recently used goes beyond that.
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/users/me/devices")]
public sealed class RegisterDeviceEndpoint(IAccountsDb db, TimeProvider clock, ICurrentUser current) : ControllerBase
{
    [HttpPut]
    public async Task<IActionResult> Put(RegisterDeviceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = current.Id;
        var device = await db.DeviceTokens.SingleOrDefaultAsync(d => d.FcmToken == request.FcmToken, cancellationToken);
        if (device is null)
            db.DeviceTokens.Add(new DeviceToken(clock, userId, request.FcmToken, request.Platform!.Value));
        else
            device.BelongTo(clock, userId, request.Platform!.Value);

        var others = await db.DeviceTokens
            .Where(d => d.UserId == userId && d.FcmToken != request.FcmToken)
            .OrderByDescending(d => d.LastUsedAt)
            .ToListAsync(cancellationToken);
        foreach (var old in others.Skip(DeviceToken.MaxDevicesPerUser - 1))
            db.DeviceTokens.Remove(old);

        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}

/// <summary>EP-013: DELETE /users/me/devices/{token}. 204 also for an unknown token or another user's (no leak).</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/users/me/devices")]
public sealed class RemoveDeviceEndpoint(IAccountsDb db, ICurrentUser current) : ControllerBase
{
    [HttpDelete("{token}")]
    public async Task<IActionResult> Delete(string token, CancellationToken cancellationToken)
    {
        var device = await db.DeviceTokens.SingleOrDefaultAsync(d => d.FcmToken == token && d.UserId == current.Id, cancellationToken);
        if (device is not null)
        {
            db.DeviceTokens.Remove(device);
            await db.SaveChangesAsync(cancellationToken);
        }

        return NoContent();
    }
}
