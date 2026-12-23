import { describe, expect, it, vi } from 'vitest';
import { requestFailureMessage } from '@ocharomarketing/connect/RequestFeedback';

import type { ArticleInput, SiteSettings } from '../src/domain/blog/BlogModels';
import {
  emptyArticle,
  emptyTopic,
  hasPublicPage,
  isShownWith,
  normalizeTags,
  publishBlockers,
  returnRefusal,
  saveRefusals,
  scheduleTimeRefusal,
  schedulingRefusal,
  settingsRefusals,
  topicRefusal,
} from '../src/domain/blog/BlogRules';
import { createBlogApi } from '../src/integration/blog/BlogApi';
import { option } from './helpers/EditorialPage';

/** A Blog API over one canned answer, with the request it was sent. */
function answering(status: number, body: unknown) {
  const fetching = vi.fn<typeof fetch>(async () => Response.json(body, { status }));
  const request = async () => {
    const [url, init] = fetching.mock.lastCall!;
    return { url: String(url), method: init?.method, body: JSON.parse(String(init?.body ?? 'null')) as unknown };
  };
  return { api: createBlogApi(fetching), request };
}
const wireTopic = { key: 'cloth', name: 'Cloth', short: 'Cloth', description: '', sortOrder: 1, revision: 5 };
const article = (changes: Partial<ArticleInput> = {}): ArticleInput => ({
  ...emptyArticle('cloth'),
  excerpt: 'Short.',
  intro: 'Intro.',
  sections: [{ heading: 'One', paragraphs: ['Text.'], list: null, sourceIndexes: null }],
  ...changes,
});

describe('the Blog wire', () => {
  it('reads a topic’s revision and saves on it', async () => {
    const listed = await answering(200, [wireTopic]).api.topics();
    expect(listed).toMatchObject({ ok: true, value: [{ key: 'cloth', revision: 5, translations: null }] });

    const { api, request } = answering(200, { ...wireTopic, revision: 6 });
    const saved = await api.saveTopic({ ...wireTopic, translations: null });
    expect(saved).toMatchObject({ ok: true, value: { revision: 6 } });
    const sent = await request();
    expect(sent).toMatchObject({ method: 'PUT', body: { expectedRevision: 5, name: 'Cloth', sortOrder: 1 } });
    expect(sent.url).toContain('/api/blog/topics/cloth');
  });

  it('refuses a topic list without revisions', async () => {
    expect((await answering(200, [{ ...wireTopic, revision: undefined }]).api.topics()).ok).toBe(false);
  });

  it('reads the scheduler’s refusal, absent or not', async () => {
    const story = { id: '1', slug: 'a', title: 'A' };
    const result = await answering(200, [story, { ...story, scheduleRefusal: 'Add: introduction.' }]).api.list({});
    expect(result.ok && result.value.map((item) => item.scheduleRefusal)).toEqual([null, 'Add: introduction.']);
  });

  it('shows the API’s reason for a conflict, and never its bare title', async () => {
    const taken = await answering(409, {
      title: 'Conflict',
      status: 409,
      detail: 'Another story already uses ‘a’.',
    }).api.get('1');
    expect(!taken.ok && requestFailureMessage(taken.failure)).toBe('Another story already uses ‘a’.');
    const bare = await answering(409, { title: 'Conflict', status: 409 }).api.get('1');
    expect(!bare.ok && requestFailureMessage(bare.failure)).not.toBe('Conflict');
  });

  it('shows the API’s reason for a refused story', async () => {
    const refusal = await answering(400, {
      title: 'Refused',
      status: 400,
      detail: 'Before publishing, add: introduction.',
    }).api.publish('1', 2);
    expect(!refusal.ok && requestFailureMessage(refusal.failure)).toContain('Before publishing, add: introduction.');
  });
});

describe('the export of the static site', () => {
  it('answers the file, or why there is none', async () => {
    const zip = createBlogApi((async () => new Response('zip')) as typeof fetch);
    const built = await zip.exportSite();
    expect(built.ok && built.value.size).toBe(3);

    const busy = await answering(429, { title: 'x', detail: 'Another export is being built.' }).api.exportSite();
    expect(!busy.ok && requestFailureMessage(busy.failure)).toBe('Another export is being built.');
  });
});

describe('publishing rules', () => {
  it('names what an Atlas object lacks', () => {
    expect(publishBlockers(article({ publication: 'atlas', kind: 'textile' }))).toEqual([
      'a supporting source',
      'an image of the identified object as the cover',
      'object record: ID, collection, place, period, materials and technique (write “unknown” where it is)',
    ]);
  });

  it('needs an occasion for a Wear guide only', () => {
    expect(publishBlockers(article({ publication: 'wear', kind: 'guide' }))).toEqual(['an occasion']);
    expect(publishBlockers(article({ publication: 'wear', kind: 'guide', occasions: ['wedding'] }))).toEqual([]);
    expect(publishBlockers(article())).toEqual([]);
  });

  it('keeps Atlas and Wear in English', () => {
    expect(hasPublicPage('atlas', 'uz')).toBe(false);
    expect(hasPublicPage('blog', 'uz')).toBe(true);
    expect(saveRefusals(article({ publication: 'wear', kind: 'guide', language: 'ru' }))).toHaveLength(1);
  });

  it('does not schedule a live story', () => {
    expect(schedulingRefusal('published')).toContain('Move it to draft');
    expect(schedulingRefusal('draft')).toBeNull();
  });

  it('needs the topic of an archived story', () => {
    expect(returnRefusal({ status: 'archived', topic: 'gone' }, ['cloth'])).toContain('“gone” was deleted');
    expect(returnRefusal({ status: 'archived', topic: 'gone' }, null)).toBeNull();
    expect(returnRefusal({ status: 'draft', topic: 'gone' }, ['cloth'])).toBeNull();
  });
});

describe('saving rules', () => {
  const many = (count: number) => Array.from({ length: count }, (_, index) => `item-${index}`);

  it.each([
    ['related stories', { relatedSlugs: many(4) }, 'up to 3 related stories'],
    ['pieces', { productIds: many(7) }, 'up to 6 catalogue products'],
    ['tags', { places: many(13) }, 'up to 12 places'],
    ['textiles', { textileSlugs: many(13) }, 'up to 12 Atlas textiles'],
    ['a long piece id', { productIds: ['x'.repeat(65)] }, 'longer than 64 characters'],
  ])('refuses %s over the limit', (_, changes, reason) => {
    const refusals = saveRefusals(article(changes));
    expect(refusals).toHaveLength(1);
    expect(refusals[0]).toContain(reason);
  });

  it('accepts every list at its limit', () => {
    const full = { relatedSlugs: many(3), productIds: many(6), places: many(12), textileSlugs: many(12) };
    expect(saveRefusals(article(full))).toEqual([]);
  });

  it('refuses settings with an image that left the library', () => {
    const settings = { title: 'Ocharo', logoSha256: 'gone', heroSha256: null, bandSha256: null } as SiteSettings;
    expect(settingsRefusals(settings, [])).toEqual(['The logo is no longer in the library. Choose or upload another.']);
    expect(settingsRefusals(settings, null)).toEqual([]);
  });

  it('refuses a topic key the API would refuse', () => {
    const named = { ...emptyTopic(0), name: 'Cloth', short: 'Cloth' };
    expect(topicRefusal({ ...named, key: 'cloth-2' }, [])).toBeNull();
    for (const key of ['', 'Cloth', 'cloth--2', '-cloth', 'x'.repeat(41)])
      expect(topicRefusal({ ...named, key }, [])).toContain('lowercase words');
  });

  it('refuses a translation the API would drop', () => {
    const named = { ...emptyTopic(0), key: 'cloth', name: 'Cloth', short: 'Cloth' };
    const texts = { name: '', short: '', description: '' };
    const refusal = (ru: typeof texts) => topicRefusal({ ...named, translations: { ru } }, []);
    expect(refusal({ ...texts, description: 'О тканях' })).toContain('Russian name');
    expect(refusal(texts)).toBeNull();
    expect(refusal({ ...texts, name: 'Ткани' })).toBeNull();
  });

  it('refuses a time the API would refuse', () => {
    const now = Date.parse('2026-12-23T05:00:00Z');
    expect(scheduleTimeRefusal('2026-12-23T05:00:30.000Z', now)).toContain('at least a minute from now');
    expect(scheduleTimeRefusal('2026-12-23T05:01:00.000Z', now)).toBeNull();
    expect(scheduleTimeRefusal(null, now)).toContain('Choose a date and time');
  });

  it('drops blank and repeated tags, keeping spaces inside one', () => {
    expect(normalizeTags([' Silk Road ', '', 'silk road', 'Bukhara'])).toEqual(['Silk Road', 'Bukhara']);
  });
});

describe('what the site shows beside a story', () => {
  it('leaves out drafts, other publications and other languages', () => {
    expect(isShownWith(option('a'), 'blog', 'en')).toBe(true);
    expect(isShownWith(option('a', { status: 'draft' }), 'blog', 'en')).toBe(false);
    expect(isShownWith(option('a', { publication: 'atlas' }), 'blog', 'en')).toBe(false);
    expect(isShownWith(option('a', { language: 'uz' }), 'blog', 'en')).toBe(false);
  });
});
