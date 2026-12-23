using System.Globalization;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Products.Models;
using OcharoMarketing.Application.Products.Repositories;
using OcharoMarketing.Domain.Core;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Products.Services;

/// <summary>Holds what a product must be before anything new is made from it.</summary>
internal static class ProductRules
{
    /// <summary>Finds a product the catalogue still lists; refuses an unknown or withdrawn one.</summary>
    public static async Task<ProductModel> FindListedAsync(
        IProductRepository products,
        string id,
        CancellationToken ct)
    {
        var product = await products.FindProductAsync(id, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Product not found."));
        RequireListed(product);
        return product;
    }

    /// <summary>Refuses a product the catalogue withdrew, naming the day.</summary>
    public static void RequireListed(ProductModel product)
    {
        if (product.WithdrawnAt is not { } withdrawnAt) return;
        var day = TimeZoneInfo.ConvertTime(withdrawnAt, TashkentCalendar.Zone)
            .ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
        throw new AppException(
            MarketingErrors.Conflict(
                ConflictReasonConstants.ProductWithdrawn,
                $"{product.Name} was withdrawn from the catalogue on {day}. Choose a product that is still listed."));
    }
}
