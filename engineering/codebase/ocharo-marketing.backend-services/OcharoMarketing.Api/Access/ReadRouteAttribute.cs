namespace OcharoMarketing.Api.Access;

/// <summary>Declares a private route that only reads though its method could write: any member may call it.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ReadRouteAttribute : Attribute;
