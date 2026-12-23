import { flushPromises, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { useBlogStore } from '../src/application/blog';
import type { ArticleDetail } from '../src/domain/blog/BlogModels';
import { blogApi } from '../src/integration/blog';
import StoryEditorPage from '../src/presentation/blog/StoryEditorPage.vue';
import {
  answer,
  button,
  mountPage,
  ok,
  question,
  refused,
  story,
  stubBlogApi,
  type MountOptions,
} from './helpers/EditorialPage';

let wrapper: VueWrapper | undefined;
let api: ReturnType<typeof stubBlogApi>;

beforeEach(() => {
  api = stubBlogApi();
  useBlogStore().error.value = null;
});
afterEach(() => {
  wrapper?.unmount();
  wrapper = undefined;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

async function open(detail: ArticleDetail = story(), options: MountOptions = {}) {
  api.get.mockResolvedValue(ok(detail));
  const mounted = await mountPage('/stories/story-1', '/stories/:id', StoryEditorPage, options);
  wrapper = mounted.wrapper;
  return mounted;
}
/** The paragraph that says `text`. */
const noticeElement = (text: string) => wrapper!.findAll('p').find((paragraph) => paragraph.text() === text)!.element;
const press = async (label: string) => {
  await button(wrapper!, label).trigger('click');
  await flushPromises();
};
const published = story({ status: 'published', publishedAt: '2026-12-23T05:00:00Z' }, 4);

describe('after a publishing act', () => {
  it('shows the story as published even when it cannot be read back', async () => {
    vi.spyOn(blogApi, 'publish').mockResolvedValue(ok(published));
    const archive = vi.spyOn(blogApi, 'archive').mockResolvedValue(refused(503));
    await open();
    api.get.mockResolvedValue(refused(503));
    await press('Publish now');
    await answer('Publish now');
    expect(wrapper!.get('.chip').text()).toBe('Published');

    await press('Archive');
    await answer('Archive');
    expect(archive).toHaveBeenCalledExactlyOnceWith('story-1', 4);
  });

  it('keeps the focus on the act that ran', async () => {
    vi.spyOn(blogApi, 'publish').mockResolvedValue(ok(published));
    await open();
    (button(wrapper!, 'Publish now').element as HTMLButtonElement).focus();
    api.get.mockResolvedValue(ok(published));
    await press('Publish now');
    await answer('Publish now');
    await vi.waitFor(() => expect(question()).toBeNull());
    expect(document.activeElement?.textContent).toContain('Publish now');
  });
});

describe('the question before an act', () => {
  it.each([
    ['Archive', story({ status: 'published' })],
    ['Move to draft', story({ status: 'published' })],
    ['Publish now', story()],
  ])('names the story: %s', async (act, detail) => {
    await open(detail);
    await press(act);
    expect(question()?.textContent).toContain('“Clothes we keep”');
  });

  it('is not asked for a time that has passed', async () => {
    const schedule = vi.spyOn(blogApi, 'schedule');
    await open();
    await wrapper!.get('#when').setValue('2020-01-10T10:00');
    await press('Schedule');
    expect(question()).toBeNull();
    expect(schedule).not.toHaveBeenCalled();
    expect(wrapper!.get('#when-refusal').text()).toContain('at least a minute from now');
    await wrapper!.get('#when').setValue('2099-01-10T10:00');
    expect(wrapper!.find('#when-refusal').exists()).toBe(false);
  });
});

describe('a story that went live while it was edited', () => {
  it('says so beside the choice', async () => {
    vi.spyOn(blogApi, 'update').mockResolvedValue(refused(409, 'The story changed.'));
    await open(story({ status: 'scheduled', publishAt: '2026-12-23T05:00:00Z' }));
    await wrapper!.get('#title').setValue('Half-finished');
    api.get.mockResolvedValue(ok(published));
    await press('Save');
    const notice = 'This story went live meanwhile. Keep mine puts your text on its page at once.';
    expect(button(wrapper!, 'Keep mine').element.compareDocumentPosition(noticeElement(notice))).toBe(
      Node.DOCUMENT_POSITION_PRECEDING,
    );
  });
});

describe('an editor without approval access', () => {
  const options: MountOptions = { permissions: ['editorial:edit'] };
  const reason = 'Only people with approval access';

  it('sees the publishing acts off, with the reason', async () => {
    const publish = vi.spyOn(blogApi, 'publish');
    api.revisions.mockResolvedValue(ok([{ revision: 1, savedAt: '2026-11-01T08:00:00Z', summary: 'Created' }]));
    await open(story(), options);
    expect(wrapper!.get('section[aria-labelledby="publishing"]').text()).toContain(reason);
    for (const act of ['Publish now', 'Archive', 'Schedule', 'Restore']) {
      expect(button(wrapper!, act).attributes('aria-disabled')).toBe('true');
      await press(act);
      expect(question()).toBeNull();
    }
    expect(publish).not.toHaveBeenCalled();
  });

  it('can save a draft, but not a live or scheduled story', async () => {
    const update = vi.spyOn(blogApi, 'update').mockResolvedValue(refused(503));
    await open(story(), options);
    await wrapper!.get('#title').setValue('Edited');
    await press('Save');
    expect(update).toHaveBeenCalledOnce();
    wrapper!.unmount();

    await open(story({ status: 'scheduled', publishAt: '2027-01-10T05:00:00Z' }), options);
    await wrapper!.get('#title').setValue('Edited');
    await press('Save');
    expect(update).toHaveBeenCalledOnce();
    expect(wrapper!.text()).toContain(reason);
  });
});
