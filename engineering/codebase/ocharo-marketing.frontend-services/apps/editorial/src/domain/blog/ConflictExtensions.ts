import {
  EditExtensions,
  type ConflictMerge,
  type ItemIdentity,
  type MergePath,
  type MergePlan,
} from '@ocharomarketing/connect/EditExtensions';

import type { ArticleInput, SiteSettings, TopicDocument } from './BlogModels';

/** @internal What tells one link from another once either side rewrote it. */
const LinkIdentity: ItemIdentity = { fields: ['label', 'url'] };
/** @internal How a story's parts relate: a picture goes with its credit, a text with its format. */
const StoryPlan: MergePlan = {
  lists: {
    sections: { fields: ['heading', 'paragraphs', 'list'] },
    sources: LinkIdentity,
    places: 'value',
    techniques: 'value',
    motifs: 'value',
    occasions: 'value',
    textileSlugs: 'value',
    relatedSlugs: 'value',
    productIds: 'value',
    sourceIndexes: 'value',
  },
  units: (mine, theirs, path) => {
    if (!path.length)
      return [
        ['publication', 'kind'],
        ['cover', 'imageProvenance'],
      ];
    const isReformatted =
      path[0] === 'sections' && path.length === 2 && (mine.format ?? 'plain') !== (theirs.format ?? 'plain');
    return isReformatted ? [['format', 'paragraphs', 'list']] : [];
  },
};
/** @internal How the site settings relate: a picture goes with its description. */
const SettingsPlan: MergePlan = {
  lists: { links: LinkIdentity },
  units: (_mine, _theirs, path) =>
    path.length
      ? []
      : [
          ['heroSha256', 'heroAlt'],
          ['bandSha256', 'bandAlt'],
        ],
};

/** @internal The words for the fields whose name does not say what the editor calls them. */
const FieldNames: Readonly<Record<string, string>> = {
  slug: 'address',
  excerpt: 'short description',
  intro: 'introduction',
  readerPromise: 'reader promise',
  takeaway: '“Take this with you”',
  closingQuestion: 'closing question',
  cardPrompt: 'card phrase',
  cover: 'cover and image credit',
  textile: 'object record',
  seoTitle: 'SEO title',
  seoDescription: 'SEO description',
  short: 'navigation label',
  sortOrder: 'order',
  sections: 'order of the sections',
  sources: 'order of the sources',
  links: 'order of the footer links',
  eyebrow: 'top line',
  mastheadDescription: 'homepage description',
  homeTitle: 'homepage title',
  homeDescription: 'meta description',
  footerTagline: 'bottom line',
  editionNote: 'publication note',
  noIndex: 'search engine setting',
  baseUrl: 'base URL',
  featuredSlug: 'featured story',
  logoSha256: 'logo',
  heroSha256: 'hero image and its description',
  bandSha256: 'wide band and its description',
};
/** @internal The word for one item of a list. */
const ItemNames: Readonly<Record<string, string>> = { sections: 'section', sources: 'source', links: 'footer link' };
/** @internal The languages a topic is translated to. */
const LanguageNames: Readonly<Record<string, string>> = { uz: 'Uzbek', ru: 'Russian' };

/** @internal Names one place both people changed. */
function describe([field = '', item, part]: MergePath, names: Readonly<Record<string, string>>): string {
  const itemName = ItemNames[field];
  if (itemName && item !== undefined) return typeof item === 'number' ? `${itemName} ${item}` : `${itemName} “${item}”`;
  if (field === 'translations' && item !== undefined)
    return [LanguageNames[item] ?? item, FieldNames[part ?? ''] ?? part ?? 'texts'].join(' ');
  return names[field] ?? FieldNames[field] ?? String(field);
}

/** @internal Names every place both people changed, each once. */
function describeAll(paths: readonly MergePath[], names: Readonly<Record<string, string>> = {}): string[] {
  return [...new Set(paths.map((path) => describe(path, names)))];
}

/** @internal Renumbers a story's citations; a citation of a source that is gone keeps a negative number. */
function cite(story: ArticleInput, places: readonly number[]): ArticleInput {
  const sections = story.sections.map((section) => ({
    ...section,
    sourceIndexes: (section.sourceIndexes ?? []).flatMap((index) => places[index] ?? []),
  }));
  return { ...story, sources: [], sections };
}

/** Extends the records Editorial saves with the answer to a save conflict. */
export const ConflictExtensions = {
  /** Merges two edits of one story; a section keeps citing the sources it cited. */
  mergeStory(base: ArticleInput, mine: ArticleInput, theirs: ArticleInput): ConflictMerge<ArticleInput> {
    const sources = EditExtensions.mergeList(base.sources, mine.sources, theirs.sources, 'sources', StoryPlan);
    const { value, overlaps, doubles } = EditExtensions.merge(
      cite(base, sources.places.base),
      cite(mine, sources.places.mine),
      cite(theirs, sources.places.theirs),
      StoryPlan,
    );
    const sections = value.sections.map((section) => {
      const cited = (section.sourceIndexes ?? []).filter((index) => index >= 0).sort((a, b) => a - b);
      return { ...section, sourceIndexes: cited.length ? cited : null };
    });
    return {
      value: { ...value, sources: sources.items, sections },
      overlaps: describeAll([...overlaps, ...sources.overlaps]),
      doubles: describeAll([...doubles, ...sources.doubles]),
    };
  },

  /** Merges two edits of one topic, its translations language by language. */
  mergeTopic(base: TopicDocument, mine: TopicDocument, theirs: TopicDocument): ConflictMerge<TopicDocument> {
    const { value, overlaps, doubles } = EditExtensions.merge(base, mine, theirs);
    return { value, overlaps: describeAll(overlaps), doubles: describeAll(doubles) };
  },

  /** Merges two edits of the site settings, the footer links one by one. */
  mergeSettings(base: SiteSettings, mine: SiteSettings, theirs: SiteSettings): ConflictMerge<SiteSettings> {
    const { value, overlaps, doubles } = EditExtensions.merge(base, mine, theirs, SettingsPlan);
    return { value, overlaps: describeAll(overlaps, { title: 'site name' }), doubles: describeAll(doubles) };
  },
} as const;
