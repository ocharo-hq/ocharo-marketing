import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { vi } from 'vitest';
import { defineComponent, h, type Component } from 'vue';
import { createMemoryHistory, createRouter, RouterView, useRoute } from 'vue-router';
import { ApiFailureFactory } from '@wod-sdk-beta/fe/foundation/http';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';
import { configureIntegration, refreshIntegration } from '@ocharomarketing/connect';

import type { ArticleDetail, StoryOption, TopicDocument } from '../../src/domain/blog/BlogModels';
import { emptyArticle } from '../../src/domain/blog/BlogRules';
import { blogApi, blogLinks } from '../../src/integration/blog';
import { SignedIn } from './EditorialApp';

/** A successful answer. */
export const ok = <T>(value: T) => ResultExtensions.ok(value);

/** A refused request with the API's own text. */
export function refused(status: number, detail?: string) {
  return ResultExtensions.fail(
    ApiFailureFactory.create('http', new Response(null, { status }), { title: 'Refused', status, detail }),
  );
}

/** A request whose answer never came: it may have been done all the same. */
export const unanswered = () => ResultExtensions.fail(ApiFailureFactory.create('transport'));

/** One stored topic. */
export function topic(key: string, revision = 1, changes: Partial<TopicDocument> = {}): TopicDocument {
  return { key, name: key, short: key, description: '', sortOrder: 0, translations: null, revision, ...changes };
}

/** One stored story that is ready to publish. */
export function story(changes: Partial<ArticleDetail['document']> = {}, revision = 3): ArticleDetail {
  return {
    id: 'story-1',
    revision,
    createdAt: '2026-11-01T08:00:00Z',
    updatedAt: '2026-11-02T08:00:00Z',
    readMinutes: 1,
    words: 2,
    scheduleRefusal: null,
    document: {
      ...emptyArticle('cloth'),
      slug: 'kept-clothes',
      title: 'Clothes we keep',
      excerpt: 'Why we keep them.',
      intro: 'A drawer.',
      sections: [{ heading: 'Why', paragraphs: ['Because.'], list: null, sourceIndexes: null }],
      status: 'draft',
      publishAt: null,
      publishedAt: null,
      translationKey: null,
      ...changes,
    },
  };
}

/** One other story, as the pickers list it. */
export function option(slug: string, changes: Partial<StoryOption> = {}): StoryOption {
  return {
    id: slug,
    slug,
    title: slug,
    status: 'published',
    publication: 'blog',
    language: 'en',
    translationKey: null,
    ...changes,
  };
}

/** Answers every read of the Blog API; a test overrides the ones it is about. */
export function stubBlogApi() {
  vi.spyOn(blogLinks, 'preview').mockReturnValue('about:blank');
  return {
    topics: vi.spyOn(blogApi, 'topics').mockResolvedValue(ok([topic('cloth')])),
    get: vi.spyOn(blogApi, 'get').mockResolvedValue(ok(story())),
    revisions: vi.spyOn(blogApi, 'revisions').mockResolvedValue(ok([])),
    list: vi.spyOn(blogApi, 'list').mockResolvedValue(ok([])),
    media: vi.spyOn(blogApi, 'media').mockResolvedValue(ok([])),
    catalogue: vi.spyOn(blogApi, 'catalogue').mockResolvedValue(ok([])),
    brand: vi
      .spyOn(blogApi, 'brand')
      .mockResolvedValue(ok({ connected: false, release: 0, logoSha256: null, links: [] })),
  };
}

export interface MountOptions {
  /** What the signed-in person may do; default edit and approve. */
  readonly permissions?: readonly string[];
}

/** Mounts one page at `path` for a signed-in editor, with empty places around it. */
export async function mountPage(path: string, routePath: string, page: Component, options: MountOptions = {}) {
  const session = { ...SignedIn, permissions: options.permissions ?? SignedIn.permissions };
  vi.stubGlobal(
    'fetch',
    vi.fn(async () => Response.json({ data: session })),
  );
  configureIntegration({ permissionNamespace: 'editorial' });
  await refreshIntegration();
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: routePath, component: page },
      { path: '/:elsewhere(.*)*', component: { template: '<p>Elsewhere</p>' } },
    ],
  });
  await router.push(path);
  // As the app does, another address opens a page anew.
  const keyed = defineComponent(() => {
    const route = useRoute();
    return () => h(RouterView, { key: route.fullPath });
  });
  const wrapper = mount(keyed, { attachTo: document.body, global: { plugins: [router] } });
  await flushPromises();
  return { wrapper, router };
}

/** The open question, or `null`. */
export const question = () => document.querySelector<HTMLElement>('[role="alertdialog"]');

/** Presses a button of the open question. */
export async function answer(label: string) {
  [...question()!.querySelectorAll('button')].find((button) => button.textContent?.trim() === label)!.click();
  await flushPromises();
}

/** Finds a button by its text; an unavailable one also carries its reason there. */
export function button(wrapper: VueWrapper, label: string) {
  const buttons = wrapper.findAll('button');
  return (
    buttons.find((candidate) => candidate.text() === label) ??
    buttons.find((candidate) => candidate.attributes('aria-disabled') && candidate.text().startsWith(label))!
  );
}
