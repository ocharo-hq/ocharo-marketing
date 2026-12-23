import type { AssetModel, WorkspaceModel } from '../../domain/marketing';
import { assetsApi } from '../../integration/assets';

/** Represents what a page shows of an image it knows by id. */
export type ShownAsset = Pick<AssetModel, 'id' | 'fileName' | 'url' | 'role' | 'archivedAt'>;

/** Extends a workspace with the images it only names; the list holds the latest ones alone. */
export const AssetLookupExtensions = {
  /** Finds an image by id; one the workspace does not list keeps its address without its name. */
  find(workspace: WorkspaceModel | null, id: string): ShownAsset {
    return (
      workspace?.assets.find((asset) => asset.id === id) ?? {
        id,
        fileName: 'Image',
        url: assetsApi.assetUrl(id),
        role: '',
        archivedAt: null,
      }
    );
  },
} as const;
