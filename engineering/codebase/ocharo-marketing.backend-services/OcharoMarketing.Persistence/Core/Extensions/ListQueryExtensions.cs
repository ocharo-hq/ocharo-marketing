using WoD.Sdk.Beta.Be.Data.EntityFrameworkCore.Paging;
using WoD.Sdk.Beta.Be.Foundation.Paging.Models;
using WoD.Sdk.Beta.Be.Web.Contracts.Paging;

namespace OcharoMarketing.Persistence.Core.Extensions;

/// <summary>Extends list reads with the page and the search text a request names.</summary>
internal static class ListQueryExtensions
{
    /// <summary>Holds the character that makes the next one literal in a search pattern.</summary>
    public const string Escape = "\\";

    /// <summary>Reads a page of an ordered query with the total across pages, each row mapped.</summary>
    /// <param name="query">The ordered query.</param>
    /// <param name="page">The page.</param>
    /// <param name="map">Maps a row to what the page carries.</param>
    /// <param name="ct">Token to cancel the read.</param>
    public static async Task<PageDto<TOut>> ToPageAsync<TIn, TOut>(
        this IQueryable<TIn> query,
        IndexedPaginationModel page,
        Func<TIn, TOut> map,
        CancellationToken ct)
    {
        var request = new PageApiRequest { PageNumber = page.PageIndex + 1, PageSize = page.PageSize };
        var rows = await query.ToPageAsync(request, cancellationToken: ct);
        return new PageDto<TOut>
        {
            Items = rows.Items.Select(map).ToArray(),
            PageNumber = rows.PageNumber,
            PageSize = rows.PageSize,
            TotalCount = rows.TotalCount,
        };
    }

    /// <summary>Returns the <c>ILIKE</c> pattern of a text anywhere in a value; none for a blank text.</summary>
    /// <param name="searchText">The text a person typed.</param>
    public static string? ToSearchPattern(this string? searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText)) return null;
        var literal = searchText.Trim().Replace(Escape, @"\\").Replace("%", @"\%").Replace("_", @"\_");
        return $"%{literal}%";
    }
}
