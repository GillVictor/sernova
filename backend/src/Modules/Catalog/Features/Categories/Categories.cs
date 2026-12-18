using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Catalog.Infrastructure;
using ServNova.Modules.Notifications.Contracts;
using ServNova.Platform;
using ServNova.SharedKernel;
using ServNova.SharedKernel.Web;

namespace ServNova.Modules.Catalog.Features.Categories;

public static class CategoryPermissions
{
    public const string Manage = "categories.manage";
}

/// <summary>EP-021: GET /categories. Public, cached: the tree of active categories.</summary>
[ApiController]
[Route(Policies.ApiBase + "/categories")]
public sealed class PublicTreeEndpoint(CategoryTree tree) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<CategoryView>> Get(CancellationToken cancellationToken) => tree.PublicAsync(cancellationToken);
}

/// <summary>EP-115: GET /admin/categories (categories.manage). The whole tree, inactive included, no cache (D35).</summary>
[ApiController]
[RequirePermission(CategoryPermissions.Manage)]
[Route(Policies.ApiBase + "/admin/categories")]
public sealed class AdminTreeEndpoint(CategoryTree tree) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<CategoryView>> Get(CancellationToken cancellationToken) => tree.AllAsync(cancellationToken);
}

public sealed record AttributeView(Guid Id, string Name, AttributeValueType ValueType, bool Required, string? Options)
{
    public static AttributeView Of(AttributeDefinition a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return new(a.Id, a.Name, a.ValueType, a.Required, a.Options);
    }
}

/// <summary>EP-022: GET /categories/{id}/attributes. Public for an active category; an inactive one only for categories.manage (D44).</summary>
[ApiController]
[Route(Policies.ApiBase + "/categories")]
public sealed class AttributesEndpoint(ICatalogDb db, ICurrentUser current) : ControllerBase
{
    [HttpGet("{id:guid}/attributes")]
    public async Task<IReadOnlyList<AttributeView>> Get(Guid id, CancellationToken cancellationToken)
    {
        var category = await db.Categories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (!category.Active && !(await current.GetPermissionsAsync(cancellationToken)).Contains(CategoryPermissions.Manage))
            throw new DomainException("NOT_FOUND");
        return await db.AttributeDefinitions.Where(a => a.CategoryId == id).OrderBy(a => a.Name)
            .Select(a => new AttributeView(a.Id, a.Name, a.ValueType, a.Required, a.Options))
            .ToListAsync(cancellationToken);
    }
}

public sealed record CreateCategoryRequest(Guid? ParentId, string Name, int? Order, ServiceFamily? Family, RequiredLevel? MinVerificationLevel);

public sealed class CreateCategoryValidator : AbstractValidator<CreateCategoryRequest>
{
    public CreateCategoryValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(Category.MaxNameLength);
        RuleFor(r => r.Order).NotNull().GreaterThanOrEqualTo(0);
        RuleFor(r => r.Family).NotNull().When(r => r.ParentId is null).IsInEnum();
        RuleFor(r => r.Family).Null().WithErrorCode(FieldCodes.NotAllowed).When(r => r.ParentId is not null); // inherited (D34)
        RuleFor(r => r.MinVerificationLevel).IsInEnum();
    }
}

/// <summary>EP-089: POST /admin/categories (categories.manage). A name is unique under one parent (409 DUPLICATE_NAME).</summary>
[ApiController]
[RequirePermission(CategoryPermissions.Manage)]
[Route(Policies.ApiBase + "/admin/categories")]
public sealed class CreateCategoryEndpoint(
    ICatalogDb db, TimeProvider clock, ICurrentUser current, CategoryTree tree, IActionLog actionLog, IDatabaseErrors errors) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(CreateCategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var level = request.MinVerificationLevel ?? RequiredLevel.N0;
        Category category;
        if (request.ParentId is { } parentId)
        {
            var parent = await db.Categories.SingleOrDefaultAsync(c => c.Id == parentId, cancellationToken)
                ?? throw DomainException.Invalid("parentId");
            category = Category.Under(clock, parent, request.Name, request.Order!.Value, level);
        }
        else
        {
            category = Category.Root(clock, request.Name, request.Order!.Value, request.Family!.Value, level);
        }

        if (await db.Categories.AnyAsync(c => c.ParentId == category.ParentId && c.NameKey == category.NameKey, cancellationToken))
            throw new DomainException("DUPLICATE_NAME");
        db.Categories.Add(category);
        actionLog.Record(new ActionRecord(current.Id, "categories.create", "category", category.Id.ToString(),
            JsonSerializer.Serialize(new { category.Name, category.ParentId })));
        await SaveAsync(db, errors, cancellationToken);
        tree.Invalidate();
        return StatusCode(StatusCodes.Status201Created, CategoryTree.View(category));
    }

    internal static async Task SaveAsync(ICatalogDb db, IDatabaseErrors errors, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (errors.IsUniqueViolation(e))
        {
            throw new DomainException("DUPLICATE_NAME");
        }
    }
}

public sealed record UpdateCategoryRequest(Patch<string?> Name, Patch<int?> Order, Patch<bool?> Active, Patch<RequiredLevel?> MinVerificationLevel);

public sealed class UpdateCategoryValidator : AbstractValidator<UpdateCategoryRequest>
{
    public UpdateCategoryValidator()
    {
        RuleFor(r => r).Must(r => r.Name.IsSet || r.Order.IsSet || r.Active.IsSet || r.MinVerificationLevel.IsSet)
            .WithErrorCode(FieldCodes.Required).OverridePropertyName("body");
        When(r => r.Name.IsSet, () => RuleFor(r => r.Name.Value).NotEmpty().MaximumLength(Category.MaxNameLength).OverridePropertyName("name"));
        When(r => r.Order.IsSet, () => RuleFor(r => r.Order.Value).NotNull().GreaterThanOrEqualTo(0).OverridePropertyName("order"));
        When(r => r.Active.IsSet, () => RuleFor(r => r.Active.Value).NotNull().OverridePropertyName("active"));
        When(r => r.MinVerificationLevel.IsSet, () => RuleFor(r => r.MinVerificationLevel.Value).NotNull().IsInEnum().OverridePropertyName("minVerificationLevel"));
    }
}

/// <summary>
/// Tells whether a category is in use (published offer, open request, prestation in progress, D44). Each
/// module that refers to categories registers one; the Catalog module asks them all before a deactivation.
/// </summary>
public interface ICategoryUsage
{
    Task<bool> IsUsedAsync(IReadOnlyCollection<Guid> categoryIds, CancellationToken cancellationToken);
}

/// <summary>EP-090: PATCH /admin/categories/{id} (categories.manage). Deactivating a category in use: 409 CATEGORY_IN_USE.</summary>
[ApiController]
[RequirePermission(CategoryPermissions.Manage)]
[Route(Policies.ApiBase + "/admin/categories")]
public sealed class UpdateCategoryEndpoint(
    ICatalogDb db,
    TimeProvider clock,
    ICurrentUser current,
    CategoryTree tree,
    IActionLog actionLog,
    IDatabaseErrors errors,
    IEnumerable<ICategoryUsage> usages) : ControllerBase
{
    [HttpPatch("{id:guid}")]
    public async Task<CategoryView> Patch(Guid id, UpdateCategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var category = await db.Categories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        var changed = new List<string>();
        if (request.Name.IsSet && request.Name.Value!.Trim() != category.Name)
        {
            category.Rename(clock, request.Name.Value);
            if (await db.Categories.AnyAsync(c => c.Id != id && c.ParentId == category.ParentId && c.NameKey == category.NameKey, cancellationToken))
                throw new DomainException("DUPLICATE_NAME");
            changed.Add("name");
        }

        if (request.Order.IsSet && request.Order.Value != category.Order)
        {
            category.Reorder(clock, request.Order.Value!.Value);
            changed.Add("order");
        }

        if (request.MinVerificationLevel.IsSet && request.MinVerificationLevel.Value != category.MinVerificationLevel)
        {
            category.RequireLevel(clock, request.MinVerificationLevel.Value!.Value);
            changed.Add("minVerificationLevel");
        }

        if (request.Active.IsSet && request.Active.Value != category.Active)
        {
            var active = request.Active.Value!.Value;
            if (active && category.ParentId is { } parentId && !await db.Categories.AnyAsync(c => c.Id == parentId && c.Active, cancellationToken))
                throw new DomainException("CATEGORY_INACTIVE");
            if (!active)
            {
                var branch = await BranchAsync(id, cancellationToken);
                foreach (var usage in usages)
                    if (await usage.IsUsedAsync(branch, cancellationToken))
                        throw new DomainException("CATEGORY_IN_USE");
            }

            category.Activate(clock, active);
            changed.Add("active");
        }

        if (changed.Count > 0)
        {
            actionLog.Record(new ActionRecord(current.Id, "categories.update", "category", id.ToString(), JsonSerializer.Serialize(new { fields = changed })));
            await CreateCategoryEndpoint.SaveAsync(db, errors, cancellationToken);
            tree.Invalidate();
        }

        return CategoryTree.View(category);
    }

    private async Task<List<Guid>> BranchAsync(Guid id, CancellationToken cancellationToken)
    {
        var all = await db.Categories.Select(c => new { c.Id, c.ParentId }).ToListAsync(cancellationToken);
        var branch = new List<Guid> { id };
        for (var i = 0; i < branch.Count; i++)
            branch.AddRange(all.Where(c => c.ParentId == branch[i]).Select(c => c.Id));
        return branch;
    }
}

public sealed record CreateAttributeRequest(string Name, AttributeValueType? ValueType, bool? Required, string? Options);

public sealed class CreateAttributeValidator : AbstractValidator<CreateAttributeRequest>
{
    public CreateAttributeValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(AttributeDefinition.MaxNameLength);
        RuleFor(r => r.ValueType).NotNull().IsInEnum();
        RuleFor(r => r.Required).NotNull();
        RuleFor(r => r.Options).MaximumLength(AttributeDefinition.MaxOptionsLength);
    }
}

/// <summary>EP-091: POST /admin/categories/{id}/attributes (categories.manage). Added only (D34, D59).</summary>
[ApiController]
[RequirePermission(CategoryPermissions.Manage)]
[Route(Policies.ApiBase + "/admin/categories")]
public sealed class CreateAttributeEndpoint(ICatalogDb db, TimeProvider clock, ICurrentUser current, IActionLog actionLog, IDatabaseErrors errors) : ControllerBase
{
    [HttpPost("{id:guid}/attributes")]
    public async Task<IActionResult> Post(Guid id, CreateAttributeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var category = await db.Categories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken) ?? throw new DomainException("NOT_FOUND");
        if (!category.Active)
            throw new DomainException("CATEGORY_INACTIVE");
        var attribute = new AttributeDefinition(clock, id, request.Name, request.ValueType!.Value, request.Required!.Value, request.Options);
        if (await db.AttributeDefinitions.AnyAsync(a => a.CategoryId == id && a.NameKey == attribute.NameKey, cancellationToken))
            throw new DomainException("DUPLICATE_NAME");
        db.AttributeDefinitions.Add(attribute);
        actionLog.Record(new ActionRecord(current.Id, "categories.add_attribute", "category", id.ToString(), JsonSerializer.Serialize(new { attribute.Name })));
        await CreateCategoryEndpoint.SaveAsync(db, errors, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, AttributeView.Of(attribute));
    }
}
