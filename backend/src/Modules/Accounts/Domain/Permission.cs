using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Domain;

/// <summary>An admin permission (contract, "Permissions admin"). The list is loaded from the seed file.</summary>
public sealed class Permission : Entity
{
    public const string PermissionsManage = "permissions.manage";

    private Permission()
    {
    }

    public Permission(TimeProvider clock, string code, string description)
        : base(clock)
    {
        Code = code;
        Description = description;
    }

    public string Code { get; private set; } = null!;

    public string Description { get; private set; } = null!;

    public void Describe(TimeProvider clock, string description)
    {
        if (description == Description)
            return;
        Description = description;
        Touch(clock);
    }
}

/// <summary>Link between a user and a permission (composite key).</summary>
public sealed class UserPermission
{
    private UserPermission()
    {
    }

    public UserPermission(Guid userId, Guid permissionId)
    {
        UserId = userId;
        PermissionId = permissionId;
    }

    public Guid UserId { get; private set; }

    public Guid PermissionId { get; private set; }

    public Permission? Permission { get; private set; }
}
