import type { ApiFailure, Page } from '@wod-sdk-beta/fe/foundation/http';
import { ResultExtensions, type Result } from '@wod-sdk-beta/fe/foundation/results';
import { offsetPaging, type LoadMoreSource } from '@wod-sdk-beta/fe/foundation/virtualization';

/** Represents one numbered page to read, the first being 1. */
export interface NumberedPageRequest {
  readonly pageNumber: number;
  readonly pageSize: number;
}

/** Creates a load-more source over an endpoint of numbered pages; rows already read are cut from a page they share. */
export function numberedPaging<TItem>(
  read: (request: NumberedPageRequest, signal: AbortSignal) => Promise<Result<Page<TItem>, ApiFailure>>,
): LoadMoreSource<TItem, number, undefined, ApiFailure> {
  return offsetPaging<TItem>(async ({ offset, limit, signal }) => {
    const result = await read({ pageNumber: Math.floor(offset / limit) + 1, pageSize: limit }, signal);
    if (!result.ok) return result;
    const { items, totalCount } = result.value;
    return ResultExtensions.ok({ items: items.slice(offset % limit), total: totalCount });
  });
}
