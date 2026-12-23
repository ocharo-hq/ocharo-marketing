import type { CardCompositionModel, PostEditModel } from '../../domain/marketing';
import type { DraftCreateUpdateApiRequest } from '../../integration/common';

/** Extends a post's edited content with the requests built from it. */
export const PostEditExtensions = {
  /** Builds the card the preview and the renderer draw. */
  toComposition(edit: PostEditModel): CardCompositionModel {
    return {
      productId: edit.productId,
      presetId: edit.presetId,
      title: edit.title,
      subtitle: edit.subtitle,
      locale: edit.locale,
      fabricAssetId: edit.fabricAssetId || undefined,
      scale: edit.scale ?? 1,
      offsetX: edit.offsetX ?? 0,
      offsetY: edit.offsetY ?? 0,
    };
  },

  /** Builds the save of a post; `expectedRevision` is absent for a new one. */
  toRequest(edit: PostEditModel, expectedRevision?: number): DraftCreateUpdateApiRequest {
    return {
      title: edit.title,
      productId: edit.productId,
      presetId: edit.presetId,
      locale: edit.locale,
      caption: edit.caption,
      channels: [...edit.channels],
      mediaIds: [...edit.mediaIds],
      expectedRevision,
      composition: {
        title: edit.title,
        subtitle: edit.subtitle,
        fabricAssetId: edit.fabricAssetId || null,
        scale: edit.scale ?? 1,
        offsetX: edit.offsetX ?? 0,
        offsetY: edit.offsetY ?? 0,
        boundMediaIds: edit.boundMediaIds.filter((id) => edit.mediaIds.includes(id)),
      },
    };
  },
} as const;
