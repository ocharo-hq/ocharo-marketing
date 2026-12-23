using OcharoMarketing.Application.Core.Models;

namespace OcharoMarketing.Tests.Support.Core;

/// <summary>Names a write as a client does, for a member of the test organization.</summary>
internal static class WriteOperations
{
    /// <summary>Returns a name no write had before.</summary>
    public static WriteOperationModel New() => new(Guid.NewGuid(), MarketingTestIdentity.Organization);
}
