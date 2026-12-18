using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Catalog.Features.Offers;
using ServNova.Modules.Catalog.Infrastructure;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Catalog.Features.Slots;

public sealed record CreateSlotRequest(DateTimeOffset? Start, DateTimeOffset? End);

public sealed class CreateSlotValidator : AbstractValidator<CreateSlotRequest>
{
    public CreateSlotValidator()
    {
        RuleFor(r => r.Start).NotNull();
        RuleFor(r => r.End).NotNull();
    }
}

/// <summary>
/// EP-033: POST /providers/me/slots. Slots belong to the profile: two offers never share a time. An overlap with
/// another slot of the provider: 409 SLOT_OVERLAP (checked under a lock on the provider).
/// </summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/providers/me/slots")]
public sealed class CreateSlotEndpoint(ICatalogDb db, TimeProvider clock, ICurrentUser current, OfferRules rules) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(CreateSlotRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rules.ActiveProviderAsync(cancellationToken);
        var slot = new Slot(clock, current.Id, request.Start!.Value, request.End!.Value);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // One provider adds one slot at a time: a transaction lock keyed on the provider (released at commit).
        var key = BitConverter.ToInt64(current.Id.ToByteArray(), 8);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
        var overlaps = await db.Slots.AnyAsync(s => s.ProviderId == current.Id && s.Start < slot.End && slot.Start < s.End, cancellationToken);
        if (overlaps)
            throw new DomainException("SLOT_OVERLAP");
        db.Slots.Add(slot);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new SlotView(slot.Id, slot.Start, slot.End));
    }
}

/// <summary>EP-034: DELETE /providers/me/slots/{slotId}. A reserved slot stays (409 SLOT_RESERVED).</summary>
[ApiController]
[Authorize]
[Route(Policies.ApiBase + "/providers/me/slots")]
public sealed class DeleteSlotEndpoint(ICatalogDb db, ICurrentUser current) : ControllerBase
{
    [HttpDelete("{slotId:guid}")]
    public async Task<IActionResult> Delete(Guid slotId, CancellationToken cancellationToken)
    {
        var slot = await db.Slots.SingleOrDefaultAsync(s => s.Id == slotId && s.ProviderId == current.Id, cancellationToken)
            ?? throw new DomainException("NOT_FOUND");
        if (slot.State == SlotState.Reserve)
            throw new DomainException("SLOT_RESERVED");
        db.Slots.Remove(slot);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
