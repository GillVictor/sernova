using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Notifications.Contracts;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Platform.Features;

public sealed record ParameterView(string Key, string Value, string Unit, string Description, DateTimeOffset ModifiedAt);

/// <summary>EP-094: GET /admin/parameters (settings.manage).</summary>
[ApiController]
[RequirePermission("settings.manage")]
[Route(Policies.ApiBase + "/admin/parameters")]
public sealed class ListParametersEndpoint(IPlatformDb db) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<ParameterView>> Get(CancellationToken cancellationToken) =>
        await db.Parameters.OrderBy(p => p.Key)
            .Select(p => new ParameterView(p.Key, p.Value, p.Unit, p.Description, p.ModifiedAt))
            .ToListAsync(cancellationToken);
}

public sealed record UpdateParameterRequest(string Value);

public sealed class UpdateParameterValidator : AbstractValidator<UpdateParameterRequest>
{
    public UpdateParameterValidator() => RuleFor(r => r.Value).NotEmpty().MaximumLength(200);
}

/// <summary>EP-095: PATCH /admin/parameters/{key} (settings.manage). Applies to new operations, no redeploy; logged.</summary>
[ApiController]
[RequirePermission("settings.manage")]
[Route(Policies.ApiBase + "/admin/parameters")]
public sealed class UpdateParameterEndpoint(
    IPlatformDb db, TimeProvider clock, ICurrentUser current, IPlatformParameters parameters, IActionLog actionLog) : ControllerBase
{
    [HttpPatch("{key}")]
    public async Task<ParameterView> Patch(string key, UpdateParameterRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parameter = await db.Parameters.SingleOrDefaultAsync(p => p.Key == key, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        var value = PlatformParameters.Parse(key, request.Value.Trim()).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (value != parameter.Value)
        {
            var before = parameter.Value;
            parameter.Change(clock, value);
            actionLog.Record(new ActionRecord(current.Id, "parameters.update", "parameter", key,
                JsonSerializer.Serialize(new { before, after = value })));
            await db.SaveChangesAsync(cancellationToken);
            parameters.Invalidate();
        }

        return new ParameterView(parameter.Key, parameter.Value, parameter.Unit, parameter.Description, parameter.ModifiedAt);
    }
}
