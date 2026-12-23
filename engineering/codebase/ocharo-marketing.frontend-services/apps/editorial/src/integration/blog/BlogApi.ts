import type { ImageEditRecipe } from '@wod-sdk-beta/fe/domain/imageEditing';
import type { MediaEditingCapabilities, MediaEditPreview } from '../../domain/blog/MediaEditingModels';
import { integrationFetch, slowIntegrationFetch } from '@ocharomarketing/connect';
import {
  ApiFailureFactory,
  createApiClient,
  rawEnvelope,
  type ResponseEnvelope,
} from '@wod-sdk-beta/fe/foundation/http';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';
import type {
  ArticleDetail,
  ArticleInput,
  ArticleSummary,
  CatalogueProduct,
  MediaView,
  ResearchImport,
  RevisionSummary,
  SettingsEnvelope,
  BrandStatus,
  SiteSettings,
  TopicDocument,
} from '../../domain/blog/BlogModels';
import {
  readBrand,
  readCatalogue,
  readDetail,
  readEditingCapabilities,
  readMedia,
  readSettings,
  readSummaries,
  readTopic,
} from './BlogDecoders';

const envelope: ResponseEnvelope = {
  unwrap: rawEnvelope.unwrap,
  toFailure: (parsed, response) =>
    ApiFailureFactory.create(
      'http',
      response,
      typeof parsed === 'object' && parsed !== null && !Array.isArray(parsed)
        ? (parsed as Record<string, unknown>)
        : null,
    ),
};
/** Validates a payload, then reads it into the model (omitted nullable fields become `null`, see `BlogDecoders`). */
function shape<T>(check: (value: unknown) => boolean, read: (value: unknown) => T = (value) => value as T) {
  return (value: unknown) =>
    check(value) ? ResultExtensions.ok(read(value)) : ResultExtensions.fail(ApiFailureFactory.create('protocol'));
}
/** Whether an omitted (`WhenWritingNull`) or `null` field, or one `test` accepts. */
const absentOr = (value: unknown, test: (present: unknown) => boolean) =>
  value === undefined || value === null || test(value);
const isObject = (value: unknown) => typeof value === 'object' && value !== null && !Array.isArray(value);
const isArray = (value: unknown) => Array.isArray(value);
const isDetail = (value: unknown) => isObject(value) && isObject((value as { document?: unknown }).document);

const isTopic = (value: unknown) =>
  isObject(value) &&
  typeof (value as TopicDocument).key === 'string' &&
  Number.isSafeInteger((value as TopicDocument).revision);
const isResearchImport = (value: unknown) =>
  isObject(value) && isArray((value as ResearchImport).created) && isArray((value as ResearchImport).skipped);

const positiveInteger = (value: unknown) => Number.isSafeInteger(value) && Number(value) > 0;
const isMedia = (value: unknown): value is MediaView => {
  if (!isObject(value)) return false;
  const media = value as Record<string, unknown>;
  return (
    typeof media.sha256 === 'string' &&
    /^[a-f0-9]{64}$/.test(media.sha256) &&
    typeof media.fileName === 'string' &&
    ['image/png', 'image/jpeg', 'image/webp'].includes(String(media.contentType)) &&
    positiveInteger(media.byteLength) &&
    absentOr(media.width, positiveInteger) &&
    absentOr(media.height, positiveInteger) &&
    media.url === `/media/${media.sha256}` &&
    absentOr(media.previewUrl, (previewUrl) => previewUrl === `/media/${media.sha256}/preview`)
  );
};
const isEditingCapabilities = (value: unknown): value is MediaEditingCapabilities => {
  if (!isObject(value)) return false;
  const c = value as Record<string, unknown>;
  if (!isObject(c.backgroundRemoval)) return false;
  const background = c.backgroundRemoval as Record<string, unknown>;
  return (
    ['crop', 'rotate', 'flip', 'resize'].every((key) => typeof c[key] === 'boolean') &&
    Array.isArray(c.formats) &&
    c.formats.length > 0 &&
    c.formats.every((format) => ['png', 'jpeg', 'webp'].includes(String(format))) &&
    ['maximumBytes', 'maximumPixels', 'maximumDimension'].every((key) => positiveInteger(c[key])) &&
    typeof background.available === 'boolean' &&
    absentOr(background.model, (model) => typeof model === 'string')
  );
};

/** @internal Reads a refused answer of a request that does not go through the JSON client. */
async function refusal(response: Response) {
  const parsed: unknown = await response.json().catch(() => null);
  const problem = isObject(parsed) ? (parsed as Record<string, unknown>) : null;
  return ResultExtensions.fail(ApiFailureFactory.create('http', response, problem));
}

/** Same-origin blog endpoints; mutations are never retried automatically. */
export function createBlogApi(fetchImplementation: typeof fetch = integrationFetch, slowFetch = fetchImplementation) {
  const client = createApiClient({ envelope, retry: false, fetch: fetchImplementation });
  /** Sends the writes that wait for a file or an outside service. */
  const slowClient = createApiClient({ envelope, retry: false, fetch: slowFetch });
  const root = '/api/blog';
  const lifecycle = (id: string, action: string, expectedRevision: number, publishAt?: string) =>
    client.post<ArticleDetail>(`${root}/articles/${id}/${action}`, {
      body: { expectedRevision, publishAt },
      decode: shape(isDetail, readDetail),
    });
  return {
    translate(id: string, language: string) {
      return client.post<ArticleDetail>(`${root}/articles/${id}/translate`, {
        body: { language },
        decode: shape(isDetail, readDetail),
      });
    },
    list(
      filter: { status?: string; topic?: string; q?: string; language?: string; publication?: string },
      signal?: AbortSignal,
    ) {
      return client.get<ArticleSummary[]>(`${root}/articles`, {
        query: filter,
        signal,
        decode: shape(isArray, readSummaries),
      });
    },
    get(id: string) {
      return client.get<ArticleDetail>(`${root}/articles/${id}`, { decode: shape(isDetail, readDetail) });
    },
    create(input: ArticleInput) {
      return client.post<ArticleDetail>(`${root}/articles`, { body: input, decode: shape(isDetail, readDetail) });
    },
    update(id: string, input: ArticleInput) {
      return client.put<ArticleDetail>(`${root}/articles/${id}`, { body: input, decode: shape(isDetail, readDetail) });
    },
    publish: (id: string, revision: number) => lifecycle(id, 'publish', revision),
    schedule: (id: string, revision: number, publishAt: string) => lifecycle(id, 'schedule', revision, publishAt),
    unpublish: (id: string, revision: number) => lifecycle(id, 'unpublish', revision),
    archive: (id: string, revision: number) => lifecycle(id, 'archive', revision),
    revisions(id: string) {
      return client.get<RevisionSummary[]>(`${root}/articles/${id}/revisions`, { decode: shape(isArray) });
    },
    restore(id: string, revision: number, expectedRevision: number) {
      return client.post<ArticleDetail>(`${root}/articles/${id}/revisions/${revision}/restore`, {
        body: { expectedRevision },
        decode: shape(isDetail, readDetail),
      });
    },
    topics() {
      return client.get<TopicDocument[]>(`${root}/topics`, {
        decode: shape(
          (value) => Array.isArray(value) && value.every(isTopic),
          (value) => (value as unknown[]).map(readTopic),
        ),
      });
    },
    /** PUT /api/blog/topics/{key}: revision 0 creates the topic, a stale one answers 409. */
    saveTopic({ key, revision, ...topic }: TopicDocument) {
      return client.put<TopicDocument>(`${root}/topics/${encodeURIComponent(key)}`, {
        body: { ...topic, expectedRevision: revision },
        decode: shape(isTopic, readTopic),
      });
    },
    deleteTopic(key: string) {
      return client.delete(`${root}/topics/${encodeURIComponent(key)}`, { response: 'empty' });
    },
    /** POST /api/blog/research/import: creates the research pack's missing stories as drafts. */
    importResearch() {
      return slowClient.post<ResearchImport>(`${root}/research/import`, { body: {}, decode: shape(isResearchImport) });
    },
    settings() {
      return client.get<SettingsEnvelope>(`${root}/settings`, { decode: shape(isObject, readSettings) });
    },
    brand() {
      return client.get<BrandStatus>(`${root}/brand`, { decode: shape(isObject, readBrand) });
    },
    saveSettings(settings: SiteSettings, expectedRevision: number) {
      return client.put<SettingsEnvelope>(`${root}/settings`, {
        body: { settings, expectedRevision },
        decode: shape(isObject, readSettings),
      });
    },
    editingCapabilities(signal: AbortSignal) {
      return client.get<MediaEditingCapabilities>(`${root}/media/editing-capabilities`, {
        signal,
        decode: shape(isEditingCapabilities, readEditingCapabilities),
      });
    },
    applyMediaEdit(sha: string, recipe: ImageEditRecipe, signal: AbortSignal) {
      return slowClient.post<MediaView>(`${root}/media/${encodeURIComponent(sha)}/edits`, {
        signal,
        body: recipe,
        decode: shape(isMedia, readMedia),
      });
    },
    async previewMediaEdit(sha: string, recipe: ImageEditRecipe, signal: AbortSignal) {
      try {
        const response = await slowFetch(`${root}/media/${encodeURIComponent(sha)}/edits/preview`, {
          method: 'POST',
          signal,
          credentials: 'same-origin',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(recipe),
        });
        if (!response.ok) return await refusal(response);
        const type = response.headers.get('Content-Type')?.split(';')[0];
        const width = Number(response.headers.get('X-Image-Width')),
          height = Number(response.headers.get('X-Image-Height'));
        if (
          !['image/png', 'image/jpeg', 'image/webp'].includes(type ?? '') ||
          !positiveInteger(width) ||
          !positiveInteger(height)
        )
          return ResultExtensions.fail(ApiFailureFactory.create('protocol'));
        const blob = await response.blob();
        if (!blob.size || blob.size > 30 * 1024 * 1024)
          return ResultExtensions.fail(ApiFailureFactory.create('protocol'));
        return ResultExtensions.ok<MediaEditPreview>({ blob, width, height });
      } catch {
        return ResultExtensions.fail(ApiFailureFactory.create(signal.aborted ? 'cancelled' : 'transport'));
      }
    },
    media() {
      return client.get<MediaView[]>(`${root}/media`, {
        decode: shape(
          (value) => Array.isArray(value) && value.every(isMedia),
          (value) => (value as unknown[]).map(readMedia),
        ),
      });
    },
    catalogue() {
      return client.get<CatalogueProduct[]>(`${root}/catalogue`, { decode: shape(isArray, readCatalogue) });
    },
    /** GET /api/blog/export/site.zip: a static copy of the site; 429 while another one is built. */
    async exportSite() {
      try {
        const response = await fetchImplementation(`${root}/export/site.zip`, { credentials: 'same-origin' });
        return response.ok ? ResultExtensions.ok(await response.blob()) : await refusal(response);
      } catch {
        return ResultExtensions.fail(ApiFailureFactory.create('transport'));
      }
    },
    /** Multipart upload stays on fetch: the JSON client serializes bodies. */
    async upload(file: File) {
      const form = new FormData();
      form.append('file', file);
      try {
        const response = await slowFetch(`${root}/media`, { method: 'POST', body: form });
        if (!response.ok) return await refusal(response);
        const parsed: unknown = await response.json().catch(() => null);
        return isObject(parsed)
          ? ResultExtensions.ok(readMedia(parsed))
          : ResultExtensions.fail(ApiFailureFactory.create('protocol'));
      } catch {
        return ResultExtensions.fail(ApiFailureFactory.create('transport'));
      }
    },
  } as const;
}

export const blogApi = createBlogApi(integrationFetch, slowIntegrationFetch);

export const blogLinks = {
  preview: (id: string) => `/preview/${id}`,
  story: (slug: string, language = 'en') => `${language === 'en' ? '' : `/${language}`}/journal/${slug}/`,
  site: '/',
  /** An image's web copy in one of the widths the API keeps (px); the original stays with the image editor. */
  media: (sha: string, width: 480 | 900 | 1400 = 480) => `/media/${sha}/preview/${width}`,
} as const;
