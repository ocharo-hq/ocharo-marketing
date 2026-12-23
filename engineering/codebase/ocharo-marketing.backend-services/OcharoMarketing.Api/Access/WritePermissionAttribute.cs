namespace OcharoMarketing.Api.Access;

/// <summary>Declares the permission a private write route needs; a write that declares none needs approval.</summary>
/// <param name="permission">The permission, <c>marketing:edit</c> or <c>marketing:approve</c>.</param>
[AttributeUsage(AttributeTargets.Method)]
public sealed class WritePermissionAttribute(string permission) : Attribute
{
    /// <summary>Gets the permission.</summary>
    public string Permission { get; } = permission;
}
