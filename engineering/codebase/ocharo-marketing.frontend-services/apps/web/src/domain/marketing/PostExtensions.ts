import { EditExtensions, type ConflictMerge, type MergePlan } from '@ocharomarketing/connect/EditExtensions';

import { ChannelLimitType } from './enums/ChannelLimitType';
import { ChannelType } from './enums/ChannelType';
import { LocaleType } from './enums/LocaleType';
import type { ChannelBreachModel } from './models/ChannelBreachModel';
import type { DraftModel } from './models/DraftModel';
import type { PostEditModel } from './models/PostEditModel';

/** @internal The limits of a post's text; every other one concerns its images. */
const TextLimits: readonly string[] = [ChannelLimitType.TextLength, ChannelLimitType.TextMissing];
/** @internal The placement of a card nobody moved. */
const DefaultPlacement = { scale: 1, offsetX: 0, offsetY: 0 } as const;

/** Represents the fields of a post that change together, so a merge never splits them. */
export interface PostPart {
  readonly label: string;
  readonly fields: readonly (keyof PostEditModel)[];
}

/** The parts of a post; its images belong with the recipe and the language they were rendered from. */
export const PostParts: readonly PostPart[] = [
  {
    label: 'Card, language and images',
    fields: [
      'title',
      'subtitle',
      'productId',
      'presetId',
      'fabricAssetId',
      'scale',
      'offsetX',
      'offsetY',
      'locale',
      'mediaIds',
      'boundMediaIds',
    ],
  },
  { label: 'Post caption', fields: ['caption'] },
  { label: 'Channels', fields: ['channels'] },
];

/** @internal How a merge keeps each part of a post whole. */
const PostPlan: MergePlan = { units: () => PostParts.map((part) => part.fields) };

/** @internal Names the parts that hold any of `fields`. */
function partsOf(fields: readonly (keyof PostEditModel)[]): string[] {
  return PostParts.filter((part) => part.fields.some((field) => fields.includes(field))).map((part) => part.label);
}

/** Extends a post with its editable content and with what a merge or a channel limit needs. */
export const PostExtensions = {
  /** Reads the editable content of a stored post. */
  toEdit(post: DraftModel): PostEditModel {
    const recipe = post.composition;
    return {
      title: recipe?.title ?? post.title,
      subtitle: recipe?.subtitle ?? '',
      productId: post.productId,
      presetId: post.presetId,
      fabricAssetId: recipe?.fabricAssetId ?? '',
      scale: recipe?.scale ?? DefaultPlacement.scale,
      offsetX: recipe?.offsetX ?? DefaultPlacement.offsetX,
      offsetY: recipe?.offsetY ?? DefaultPlacement.offsetY,
      mediaIds: [...post.mediaIds],
      boundMediaIds: (recipe?.boundMediaIds ?? []).filter((id) => post.mediaIds.includes(id)),
      locale: post.locale,
      caption: post.caption,
      channels: [...post.channels],
    };
  },

  /** Creates the content a new post starts from. */
  createEdit(start: Pick<PostEditModel, 'title' | 'productId' | 'presetId'>): PostEditModel {
    return {
      ...start,
      ...DefaultPlacement,
      subtitle: '',
      fabricAssetId: '',
      mediaIds: [],
      boundMediaIds: [],
      locale: LocaleType.Uzbek,
      caption: '',
      channels: [ChannelType.Instagram],
    };
  },

  /** Names the parts any of `fields` belongs to. */
  partsOf,

  /** Lays the parts edited since `base` over `theirs`, naming the ones both changed. */
  merge(base: PostEditModel, mine: PostEditModel, theirs: PostEditModel): ConflictMerge<PostEditModel> {
    const { value, overlaps } = EditExtensions.merge(base, mine, theirs, PostPlan);
    return { value, overlaps: partsOf(overlaps.map(([field]) => field as keyof PostEditModel)), doubles: [] };
  },

  /** Lists the limits the post's text breaks. */
  textBreaches(breaches: readonly ChannelBreachModel[]): ChannelBreachModel[] {
    return breaches.filter((item) => TextLimits.includes(item.limit));
  },

  /** Lists the limits one image breaks, or for `null` the ones the images break together. */
  imageBreaches(breaches: readonly ChannelBreachModel[], assetId: string | null): ChannelBreachModel[] {
    return breaches.filter((item) => !TextLimits.includes(item.limit) && item.assetId === assetId);
  },
} as const;
