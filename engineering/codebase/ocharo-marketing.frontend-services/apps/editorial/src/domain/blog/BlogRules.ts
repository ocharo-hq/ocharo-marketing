import type {
  ArticleDocument,
  ArticleInput,
  ArticleStatus,
  MediaView,
  SiteSettings,
  StoryOption,
  TopicDocument,
} from './BlogModels';

export const statusLabels: Record<ArticleStatus, string> = {
  draft: 'Draft',
  scheduled: 'Scheduled',
  published: 'Published',
  archived: 'Archived',
};

/** The limits the API holds a story's lists to. */
export const StoryLimits = {
  TagCount: 12,
  TagLength: 80,
  TextileCount: 12,
  RelatedCount: 3,
  PieceCount: 6,
  PieceIdLength: 64,
  TopicKeyLength: 40,
  /** The shortest wait before a scheduled story goes live (ms). */
  ScheduleLeadMs: 60_000,
  /** The most the library can ever take (bytes); a host may take less, and its answer says how much. */
  PhotoSize: 20 * 1024 * 1024,
} as const;

/** The languages a topic is translated to, as the editor names them. */
const TranslationNames: Readonly<Record<string, string>> = { uz: 'Uzbek', ru: 'Russian' };
/** The refusal of a story no public page would show. */
const EnglishOnly = 'Atlas and Wear have English pages only. Keep this story in English.';
/** The story's tag lists and the word each refusal names them by. */
const TagLists = [
  ['places', 'places'],
  ['techniques', 'techniques'],
  ['motifs', 'motifs'],
  ['occasions', 'occasions'],
] as const;
/** The parts of an object record Atlas needs before it publishes one. */
const ObjectIdentity = ['objectId', 'collection', 'place', 'period', 'materials', 'technique'] as const;

/** Converts a title into a public address: lowercase words joined by hyphens. */
export function slugify(title: string): string {
  return title
    .toLowerCase()
    .replace(/[‘’ʻʼ']/g, '')
    .normalize('NFKD')
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 90)
    .replace(/-+$/g, '');
}

/** Paragraph textarea ⇄ list: blank lines separate paragraphs. */
export function splitParagraphs(text: string): string[] {
  return text
    .split(/\n\s*\n/)
    .map((p) => p.replace(/\s*\n\s*/g, ' ').trim())
    .filter((p) => p.length > 0);
}

export function joinParagraphs(paragraphs: string[]): string {
  return paragraphs.join('\n\n');
}

/** List textarea ⇄ list: one item per line. */
export function splitLines(text: string): string[] | null {
  const lines = text
    .split('\n')
    .map((l) => l.trim())
    .filter((l) => l.length > 0);
  return lines.length ? lines : null;
}

/** Words and reading time, matching the server's 200 words/minute estimate. */
export function readingStats(input: Pick<ArticleInput, 'intro' | 'takeaway' | 'closingQuestion' | 'sections'>) {
  const texts = [
    input.intro ?? '',
    input.takeaway ?? '',
    input.closingQuestion ?? '',
    ...input.sections.flatMap((s) => [...s.paragraphs, ...(s.list ?? [])]),
  ];
  const words = texts.reduce((sum, text) => sum + text.split(/\s+/).filter((w) => w.length > 0).length, 0);
  return { words, minutes: Math.max(1, Math.ceil(words / 200)) };
}

/** Trims a tag list, dropping blank and repeated tags as the API does. */
export function normalizeTags(tags: readonly string[]): string[] {
  const distinct = new Map<string, string>();
  for (const tag of tags) {
    const text = tag.trim();
    if (text && !distinct.has(text.toLowerCase())) distinct.set(text.toLowerCase(), text);
  }
  return [...distinct.values()];
}

/** Tells whether a publication has pages in a language: Atlas and Wear are English only. */
export function hasPublicPage(publication: string | undefined, language: string): boolean {
  return (publication ?? 'blog') === 'blog' || language === 'en';
}

/** Tells whether the site shows a story among a publication's stories in one language. */
export function isShownWith(story: StoryOption, publication: string | undefined, language: string): boolean {
  return (
    story.status === 'published' &&
    (story.publication ?? 'blog') === (publication ?? 'blog') &&
    story.language === language
  );
}

/** What still blocks publication (mirrors the API rule); empty when publishable. */
export function publishBlockers(
  input: Pick<
    ArticleInput,
    | 'publication'
    | 'kind'
    | 'excerpt'
    | 'intro'
    | 'sections'
    | 'cover'
    | 'sources'
    | 'occasions'
    | 'textile'
    | 'imageProvenance'
  >,
): string[] {
  const missing: string[] = [];
  const { cover, textile } = input;
  if (!input.excerpt?.trim()) missing.push('short description');
  if (!input.intro?.trim()) missing.push('introduction');
  if (!input.sections.length || input.sections.some((s) => !s.paragraphs.some((p) => p.trim())))
    missing.push('at least one section, with a paragraph in each');
  if (cover && (!cover.alt.trim() || !cover.caption.trim())) missing.push('cover description and caption');
  if (input.publication === 'atlas') {
    if (!input.sources.length) missing.push('a supporting source');
    if (input.kind === 'textile' || input.kind === 'archive') {
      if (!cover) missing.push('an image of the identified object as the cover');
      if (!textile || ObjectIdentity.some((field) => !textile[field]?.trim()))
        missing.push(
          'object record: ID, collection, place, period, materials and technique (write “unknown” where it is)',
        );
    }
    if (cover && !input.imageProvenance) missing.push('image credit, rights and source');
  }
  if (input.publication === 'wear' && !input.occasions?.length) missing.push('an occasion');
  return missing;
}

/** Why the API would refuse this story's save, one sentence each; the API alone judges the topic. */
export function saveRefusals(input: ArticleInput): string[] {
  const refusals: string[] = [];
  const isObject = input.kind === 'textile' || input.kind === 'archive';
  if (!hasPublicPage(input.publication, input.language)) refusals.push(EnglishOnly);
  if (isObject && input.publication !== 'atlas') refusals.push('Object records belong to Atlas.');
  if (input.publication === 'wear' && input.kind !== 'guide') refusals.push('Wear content must be a guide.');
  for (const [field, name] of TagLists) {
    const tags = input[field] ?? [];
    if (tags.length > StoryLimits.TagCount) refusals.push(`Use up to ${StoryLimits.TagCount} ${name}.`);
    if (tags.some((tag) => tag.length > StoryLimits.TagLength))
      refusals.push(`Keep each of the ${name} within ${StoryLimits.TagLength} characters.`);
  }
  if ((input.textileSlugs?.length ?? 0) > StoryLimits.TextileCount)
    refusals.push(`Link up to ${StoryLimits.TextileCount} Atlas textiles.`);
  if (input.relatedSlugs.length > StoryLimits.RelatedCount)
    refusals.push(`Choose up to ${StoryLimits.RelatedCount} related stories.`);
  if (input.productIds.length > StoryLimits.PieceCount)
    refusals.push(`Choose up to ${StoryLimits.PieceCount} catalogue products.`);
  if (input.productIds.some((id) => id.length > StoryLimits.PieceIdLength))
    refusals.push(`A catalogue product ID is longer than ${StoryLimits.PieceIdLength} characters. Remove it.`);
  return refusals;
}

/** Why a story cannot be scheduled from its status; `null` when it can. */
export function schedulingRefusal(status: ArticleStatus): string | null {
  return status === 'published'
    ? 'The story is live. Move it to draft before scheduling it, or it would leave the site until then.'
    : null;
}

/** Why a story cannot go live at an instant; `null` when it can. */
export function scheduleTimeRefusal(at: string | null, now = Date.now()): string | null {
  if (!at) return 'Choose a date and time.';
  return Date.parse(at) < now + StoryLimits.ScheduleLeadMs
    ? 'Choose a time at least a minute from now, in Tashkent time.'
    : null;
}

/** Why the library would refuse a photo by its size; `null` when it would not. */
export function photoRefusal({ name, size }: Pick<File, 'name' | 'size'>): string | null {
  const megabytes = (bytes: number) => Math.ceil(bytes / 1024 / 1024);
  return size > StoryLimits.PhotoSize
    ? `“${name}” is ${megabytes(size)} MB. The library takes no photo over ${megabytes(StoryLimits.PhotoSize)} MB.`
    : null;
}

/** Why an archived story cannot come back; `null` when it can, or when the topics are not read yet. */
export function returnRefusal(
  document: Pick<ArticleDocument, 'status' | 'topic'>,
  topicKeys: readonly string[] | null,
): string | null {
  return document.status === 'archived' && topicKeys && !topicKeys.includes(document.topic)
    ? `The topic “${document.topic}” was deleted. Choose another topic and save before you bring the story back.`
    : null;
}

/** Why the site settings cannot be saved, one sentence each; `media` is `null` until the library is read. */
export function settingsRefusals(settings: SiteSettings, media: readonly MediaView[] | null): string[] {
  const refusals: string[] = [];
  if (!settings.title.trim()) refusals.push('The site needs a name.');
  const images = [
    [settings.logoSha256, 'logo'],
    [settings.heroSha256, 'hero image'],
    [settings.bandSha256, 'wide band image'],
  ] as const;
  for (const [sha256, name] of images)
    if (sha256 && media && !media.some((image) => image.sha256 === sha256))
      refusals.push(`The ${name} is no longer in the library. Choose or upload another.`);
  if (settings.heroSha256 && !settings.heroAlt.trim()) refusals.push('Describe the hero image.');
  if (settings.bandSha256 && !settings.bandAlt.trim()) refusals.push('Describe the wide band image.');
  return refusals;
}

/** Why a topic cannot be saved; `takenKeys` are the keys of the other topics. */
export function topicRefusal(topic: TopicDocument, takenKeys: readonly string[]): string | null {
  if (topic.key.length > StoryLimits.TopicKeyLength || !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(topic.key))
    return `The key must be lowercase words joined by single hyphens, up to ${StoryLimits.TopicKeyLength} characters.`;
  if (takenKeys.includes(topic.key)) return `A topic with the key “${topic.key}” already exists. Choose another key.`;
  if (!topic.name.trim() || !topic.short.trim()) return 'A topic needs a name and a navigation label.';
  for (const [language, text] of Object.entries(topic.translations ?? {})) {
    const name = TranslationNames[language] ?? language;
    if (!text.name.trim() && (text.short.trim() || text.description.trim()))
      return `Add the ${name} name, or clear the other ${name} texts. They are not kept without a name.`;
  }
  return null;
}

export function toInput(document: ArticleDocument, expectedRevision?: number): ArticleInput {
  return {
    expectedRevision,
    publication: document.publication ?? 'blog',
    kind: document.kind ?? 'story',
    places: [...(document.places ?? [])],
    techniques: [...(document.techniques ?? [])],
    motifs: [...(document.motifs ?? [])],
    occasions: [...(document.occasions ?? [])],
    textileSlugs: [...(document.textileSlugs ?? [])],
    textile: document.textile ? { ...document.textile } : null,
    imageProvenance: document.imageProvenance ? { ...document.imageProvenance } : null,
    slug: document.slug,
    topic: document.topic,
    language: document.language,
    title: document.title,
    excerpt: document.excerpt,
    intro: document.intro,
    format: document.format,
    readerPromise: document.readerPromise,
    sections: structuredClone(document.sections),
    takeaway: document.takeaway,
    closingQuestion: document.closingQuestion,
    sources: structuredClone(document.sources),
    relatedSlugs: [...document.relatedSlugs],
    cardPrompt: document.cardPrompt,
    cover: document.cover ? { ...document.cover } : null,
    productIds: [...document.productIds],
    seoTitle: document.seoTitle,
    seoDescription: document.seoDescription,
    translationKey: document.translationKey,
  };
}

export const languageLabels: Record<string, string> = { en: 'English', uz: 'O‘zbekcha', ru: 'Русский' };

export function emptyArticle(topic: string): ArticleInput {
  return {
    publication: 'blog',
    kind: 'story',
    places: [],
    techniques: [],
    motifs: [],
    occasions: [],
    textileSlugs: [],
    textile: null,
    imageProvenance: null,
    slug: '',
    topic,
    language: 'en',
    title: '',
    excerpt: null,
    intro: null,
    format: null,
    readerPromise: null,
    sections: [{ heading: '', paragraphs: [], list: null, sourceIndexes: null }],
    takeaway: null,
    closingQuestion: null,
    sources: [],
    relatedSlugs: [],
    cardPrompt: null,
    cover: null,
    productIds: [],
    seoTitle: null,
    seoDescription: null,
  };
}

export function emptyTopic(sortOrder: number): TopicDocument {
  return { key: '', name: '', short: '', description: '', sortOrder, translations: null, revision: 0 };
}

/** Retains each publication's authored public route when linking from the desk. */
export function publicationPath(document: {
  slug: string;
  language?: string;
  publication?: string;
  kind?: string;
}): string {
  if (document.publication === 'atlas')
    return `/atlas/${document.kind === 'textile' || document.kind === 'archive' ? 'textiles' : 'stories'}/${document.slug}/`;
  if (document.publication === 'wear') return `/wear/guides/${document.slug}/`;
  return `${document.language && document.language !== 'en' ? '/' + document.language : ''}/journal/${document.slug}/`;
}
