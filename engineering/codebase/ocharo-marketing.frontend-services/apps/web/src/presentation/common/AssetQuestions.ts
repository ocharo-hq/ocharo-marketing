import type { ConfirmRequest } from '@ocharomarketing/connect/ConfirmModal.vue';

import type { AssetModel } from '../../domain/marketing';

/** Creates the question asked before an image is deleted for good. */
export function createDeleteImageQuestion({ fileName }: AssetModel): ConfirmRequest {
  return {
    title: 'Delete this image?',
    description: `${fileName} is removed for good. An image a product, post or plan still uses is kept.`,
    action: 'Delete image',
  };
}
