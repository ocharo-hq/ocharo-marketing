import { shallowRef, toValue, type MaybeRefOrGetter } from 'vue';
import { useDebouncedValue } from '@wod-sdk-beta/fe/foundation/async';
import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';
import type { Result } from '@wod-sdk-beta/fe/foundation/results';
import { useLoadMore } from '@wod-sdk-beta/fe/foundation/virtualization';

import type { AssetModel } from '../../domain/marketing';
import { assetsApi } from '../../integration/assets';
import { numberedPaging, useMarketingWorkspace } from '../common';

/** @internal How long typing settles before the library is searched (ms). */
const SearchDelayMs = 250;
/** @internal The status of an image that is gone. */
const NotFoundStatus = 404;

/** Defines which part of the image library a picker shows. */
export interface AssetLibraryOptions {
  /** The element whose direct children are the images. */
  readonly list: MaybeRefOrGetter<HTMLElement | null>;
  readonly isArchived: MaybeRefOrGetter<boolean>;
  /** Whether the library is on screen; nothing is read before. */
  readonly isEnabled: MaybeRefOrGetter<boolean>;
}

/** Manages the stored images page by page, with their search, archive and deletion. */
export function useAssetLibrary({ list, isArchived, isEnabled }: AssetLibraryOptions) {
  const desk = useMarketingWorkspace();
  const search = shallowRef('');
  const searchText = useDebouncedValue(() => search.value.trim(), SearchDelayMs);
  const loader = useLoadMore<AssetModel, number>({
    source: numberedPaging((page, signal) =>
      assetsApi.getAssetPage(
        { ...page, isArchived: toValue(isArchived), searchText: searchText.value || undefined },
        signal,
      ),
    ),
    key: (asset) => asset.id,
    list,
    query: () => [toValue(isArchived), searchText.value],
    layout: 'grid',
    isWindowed: false,
    isEnabled,
    onFailure: (failure) => (desk.error.value = desk.failureMessage(failure) || null),
  });

  /** Runs one act on an image; one somebody else deleted leaves the list too. */
  async function act<T>(label: string, { id }: AssetModel, operation: () => Promise<Result<T, ApiFailure>>) {
    const result = await desk.execute(label, operation);
    if (!result.ok && result.failure.status === NotFoundStatus) loader.remove(id);
    return result;
  }

  /** Takes an image off the library; the API names what still uses it. */
  async function archive(asset: AssetModel): Promise<void> {
    const result = await act('archive-asset', asset, () => assetsApi.archiveAsset(asset.id));
    if (!result.ok) return;
    loader.remove(asset.id);
    desk.notice.value = 'Image archived. Find it under Archived.';
  }

  /** Brings an archived image back. */
  async function restore(asset: AssetModel): Promise<void> {
    const result = await act('restore-asset', asset, () => assetsApi.restoreAsset(asset.id));
    if (!result.ok) return;
    loader.remove(asset.id);
    desk.notice.value = 'Image restored to the library.';
  }

  /** Deletes an image for good; the API names what still uses it. */
  async function remove(asset: AssetModel): Promise<void> {
    const result = await act('delete-asset', asset, () => assetsApi.deleteAsset(asset.id));
    if (!result.ok) return;
    loader.remove(asset.id);
    desk.notice.value = 'Image deleted.';
  }

  return { search, loader, archive, restore, remove };
}
