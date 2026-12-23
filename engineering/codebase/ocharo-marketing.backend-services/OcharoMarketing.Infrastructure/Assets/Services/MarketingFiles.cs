using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WoD.Sdk.Beta.Be.Files;
using WoD.Sdk.Beta.Be.Files.References;
using WoD.Sdk.Beta.Be.Files.Store;
using WoD.Sdk.Beta.Be.Files.Uploads;
using WoD.Sdk.Beta.Be.Files.Urls;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Foundation.Results;
using WoD.Sdk.Beta.Be.Storage.Core;

namespace OcharoMarketing.Infrastructure.Assets.Services;

/// <summary>Holds the names Marketing's files carry in WoD Files, the same the migration manifest gives.</summary>
public static class MarketingFiles
{
    /// <summary>The app every Marketing file belongs to: Marketing's Identity client id.</summary>
    public const string AppId = "marketing";

    /// <summary>The record type of the reference that keeps an asset alive; its id is the bytes' SHA-256.</summary>
    public const string AssetReference = "marketing.asset";

    /// <summary>The record type of the reference that keeps an export ZIP alive; its id is its SHA-256.</summary>
    public const string ExportReference = "marketing.export";
}
