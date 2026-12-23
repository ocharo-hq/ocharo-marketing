import { flushPromises, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { useBlogStore } from '../src/application/blog';
import type { ArticleSummary } from '../src/domain/blog/BlogModels';
import { blogApi } from '../src/integration/blog';
import StoriesPage from '../src/presentation/blog/StoriesPage.vue';
import { button, mountPage, ok, refused, stubBlogApi, topic } from './helpers/EditorialPage';

let wrapper: VueWrapper | undefined;
let api: ReturnType<typeof stubBlogApi>;

const summary = (index: number, changes: Partial<ArticleSummary> = {}): ArticleSummary => ({
  id: `story-${index}`,
  slug: `story-${index}`,
  revision: 1,
  topic: 'cloth',
  language: 'en',
  title: `Story ${index}`,
  excerpt: null,
  status: 'draft',
  publishAt: null,
  publishedAt: null,
  updatedAt: '2026-11-02T08:00:00Z',
  readMinutes: 1,
  words: 2,
  hasCover: false,
  productCount: 0,
  translationKey: null,
  publication: 'blog',
  kind: 'story',
  scheduleRefusal: null,
  ...changes,
});

beforeEach(() => {
  api = stubBlogApi();
  useBlogStore().topics.value = [topic('cloth')];
});
afterEach(() => {
  wrapper?.unmount();
  wrapper = undefined;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

async function open(stories: ArticleSummary[]) {
  api.list.mockResolvedValue(ok(stories));
  ({ wrapper } = await mountPage('/', '/', StoriesPage));
}
const rows = () => wrapper!.findAll('tbody tr');

describe('the story list', () => {
  it('shows a page of stories at a time from one read', async () => {
    await open(Array.from({ length: 45 }, (_, index) => summary(index)));
    const firstPage = rows().length;
    expect(firstPage).toBeLessThan(45);
    expect(wrapper!.text()).toContain('45');

    await wrapper!
      .findAll('button')
      .find((candidate) => /show more|load more/i.test(candidate.text()))!
      .trigger('click');
    await flushPromises();
    expect(rows().length).toBeGreaterThan(firstPage);
    expect(api.list).toHaveBeenCalledOnce();
  });

  it('says why a scheduled story cannot go live', async () => {
    await open([
      summary(1, {
        status: 'scheduled',
        publishAt: '2027-01-10T05:00:00Z',
        scheduleRefusal: 'Before publishing, add: introduction.',
      }),
    ]);
    expect(rows()[0]!.text()).toContain('Before publishing, add: introduction.');
    expect(wrapper!.get('thead').text()).toContain('Published');
  });

  it('imports the research once however often the button is pressed', async () => {
    let settle!: (value: ReturnType<typeof ok<{ created: string[]; skipped: string[] }>>) => void;
    const importResearch = vi
      .spyOn(blogApi, 'importResearch')
      .mockReturnValue(new Promise((resolve) => (settle = resolve)));
    await open([summary(1)]);
    const run = button(wrapper!, 'Import research drafts');
    await run.trigger('click');
    await run.trigger('click');
    expect(importResearch).toHaveBeenCalledOnce();

    settle(ok({ created: ['a', 'b'], skipped: ['c'] }));
    await flushPromises();
    expect(wrapper!.text()).toContain('Imported 2 drafts; preserved 1 existing items.');
    expect(api.list).toHaveBeenCalledTimes(2);
  });

  it('does not offer the import to a person who may only read', async () => {
    const importResearch = vi.spyOn(blogApi, 'importResearch');
    api.list.mockResolvedValue(ok([summary(1)]));
    ({ wrapper } = await mountPage('/', '/', StoriesPage, { permissions: [] }));
    const run = button(wrapper, 'Import research drafts');
    expect(run.text()).toContain('Only people with editing access can do this.');
    await run.trigger('click');
    expect(importResearch).not.toHaveBeenCalled();
  });

  it('reports an import that failed', async () => {
    vi.spyOn(blogApi, 'importResearch').mockResolvedValue(refused(503));
    await open([summary(1)]);
    await button(wrapper!, 'Import research drafts').trigger('click');
    await flushPromises();
    expect(useBlogStore().error.value).toBeTruthy();
    expect(wrapper!.text()).not.toContain('Imported');
  });
});
