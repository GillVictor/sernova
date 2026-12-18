using ServNova.SharedKernel;

namespace ServNova.Modules.Catalog.Domain;

#pragma warning disable CA1707
/// <summary>FamilleService (dictionary): the root of a category tree, inherited by its children.</summary>
public enum ServiceFamily { Numerique, Domicile, Travaux, Vente }

/// <summary>TypeValeur (dictionary).</summary>
public enum AttributeValueType { Texte, Nombre, Booleen, Liste }

/// <summary>Niveau (dictionary), the verification level required to publish or answer in a category.</summary>
public enum RequiredLevel { N0, N1, N2, N3 }
#pragma warning restore CA1707

/// <summary>Categorie (dictionary). Managed by administrators only (D55: providers choose, never create).</summary>
public sealed class Category : Entity
{
    public const int MaxNameLength = 80;

    private Category()
    {
    }

    private Category(TimeProvider clock, Guid? parentId, string name, int order, ServiceFamily family, RequiredLevel level)
        : base(clock)
    {
        ParentId = parentId;
        Rename(clock, name);
        Order = order;
        Family = family;
        MinVerificationLevel = level;
        Active = true;
    }

    public static Category Root(TimeProvider clock, string name, int order, ServiceFamily family, RequiredLevel level) =>
        new(clock, null, name, order, family, level);

    /// <summary>A sub-category inherits the family; it cannot be created under an inactive parent (D44).</summary>
    public static Category Under(TimeProvider clock, Category parent, string name, int order, RequiredLevel level)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (!parent.Active)
            throw new DomainException("CATEGORY_INACTIVE");
        return new Category(clock, parent.Id, name, order, parent.Family, level);
    }

    public Guid? ParentId { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>Lower case, for the uniqueness of a name under one parent.</summary>
    public string NameKey { get; private set; } = null!;

    public int Order { get; private set; }

    public bool Active { get; private set; }

    public ServiceFamily Family { get; private set; }

    public RequiredLevel MinVerificationLevel { get; private set; }

    public void Rename(TimeProvider clock, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = name.Trim();
        if (name.Length is 0 or > MaxNameLength)
            throw DomainException.Invalid("name", name.Length == 0 ? FieldCodes.Required : FieldCodes.TooLong);
        Name = name;
        NameKey = name.ToLowerInvariant();
        Touch(clock);
    }

    public void Reorder(TimeProvider clock, int order)
    {
        Order = order;
        Touch(clock);
    }

    public void RequireLevel(TimeProvider clock, RequiredLevel level)
    {
        MinVerificationLevel = level;
        Touch(clock);
    }

    public void Activate(TimeProvider clock, bool active)
    {
        Active = active;
        Touch(clock);
    }
}

/// <summary>DefinitionAttribut (dictionary). Optional in V1 (D59): added only, never changed or deleted.</summary>
public sealed class AttributeDefinition : Entity
{
    public const int MaxNameLength = 60;
    public const int MaxOptionsLength = 500;

    private AttributeDefinition()
    {
    }

    public AttributeDefinition(TimeProvider clock, Guid categoryId, string name, AttributeValueType valueType, bool required, string? options)
        : base(clock)
    {
        CategoryId = categoryId;
        Name = name.Trim();
        NameKey = Name.ToLowerInvariant();
        ValueType = valueType;
        Required = required;
        Options = NormalizeOptions(valueType, options);
    }

    public Guid CategoryId { get; private set; }

    public string Name { get; private set; } = null!;

    public string NameKey { get; private set; } = null!;

    public AttributeValueType ValueType { get; private set; }

    public bool Required { get; private set; }

    public string? Options { get; private set; }

    /// <summary>D34: comma-separated, spaces trimmed, no empty item, no duplicate; required for Liste, forbidden otherwise.</summary>
    public static string? NormalizeOptions(AttributeValueType valueType, string? options)
    {
        if (valueType != AttributeValueType.Liste)
            return string.IsNullOrWhiteSpace(options) ? null : throw DomainException.Invalid("options", FieldCodes.NotAllowed);
        if (string.IsNullOrWhiteSpace(options))
            throw DomainException.Invalid("options", FieldCodes.Required);
        var items = options.Split(',').Select(o => o.Trim()).ToList();
        if (items.Any(i => i.Length == 0))
            throw DomainException.Invalid("options");
        if (items.Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Count)
            throw DomainException.Invalid("options", FieldCodes.Duplicate);
        var joined = string.Join(",", items);
        return joined.Length > MaxOptionsLength ? throw DomainException.Invalid("options", FieldCodes.TooLong) : joined;
    }
}
