using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using OcharoMarketing.Infrastructure.Core;

namespace OcharoMarketing.Api.Assets.Filters;

/// <summary>Lets an upload carry the largest asset the options allow, with room for its form fields.</summary>
/// <remarks>Runs before the form is read; the attributes that do this take constants only.</remarks>
public sealed class AssetUploadLimitFilter(IOptions<MarketingOptions> options) : IAuthorizationFilter
{
    private const long FormFieldBytes = 1_048_576;

    /// <inheritdoc />
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var http = context.HttpContext;
        var maximum = options.Value.MaximumAssetBytes + FormFieldBytes;
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } body)
            body.MaxRequestBodySize = maximum;
        if (http.Features.Get<IFormFeature>() is null or { Form: null })
            http.Features.Set<IFormFeature>(
                new FormFeature(http.Request, new FormOptions { MultipartBodyLengthLimit = maximum }));
    }
}
