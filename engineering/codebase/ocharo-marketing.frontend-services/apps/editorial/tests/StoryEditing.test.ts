import { flushPromises, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { nextTick } from 'vue';

import { useBlogStore } from '../src/application/blog';
import type { ArticleDetail } from '../src/domain/blog/BlogModels';
import { blogApi } from '../src/integration/blog';
import StoryEditorPage from '../src/presentation/blog/StoryEditorPage.vue';
import {
  answer,
  button,
  mountPage,
  ok,
  option,
  question,
  refused,
  story,
  stubBlogApi,
  topic,
  unanswered,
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
  vi.unstubAllEnvs();
});

async function open(detail: ArticleDetail = story()) {
  api.get.mockResolvedValue(ok(detail));
  const mounted = await mountPage('/stories/story-1', '/stories/:id', StoryEditorPage);
  wrapper = mounted.wrapper;
  await useBlogStore().loadTopics();
  await flushPromises();
  return mounted;
}
/** Types into a field one key at a time, the way a browser reports each. */
async function type(field: { element: Element }, text: string) {
  const input = field.element as HTMLInputElement;
  for (const key of text) {
    const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true });
    input.dispatchEvent(event);
    if (!event.defaultPrevented) {
      input.value += key;
      input.dispatchEvent(new Event('input', { bubbles: true }));
    }
    await nextTick();
  }
}
/** The payload of the last save. */
const saved = (update: { mock: { lastCall?: unknown[] } }) => update.mock.lastCall![1] as Record<string, unknown>;

describe('typing tags', () => {
  it.each([
    ['a,b', ['a', 'b']],
    ['Silk Road,Bukhara', ['Silk Road', 'Bukhara']],
    ['silk,Silk', ['silk']],
  ])('keeps %s as it is typed', async (typed, tags) => {
    const update = vi.spyOn(blogApi, 'update').mockResolvedValue(refused(503));
    await open();
    const places = wrapper!.get('#story-places');
    await type(places, typed);
    await places.trigger('blur');

    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(saved(update).places).toEqual(tags);
  });

  it('splits a pasted list and holds the page while text is not a tag yet', async () => {
    const { router } = await open();
    await wrapper!.get('#story-occasions').setValue('wedding, new year, every');
    expect((wrapper!.get('#story-occasions').element as HTMLInputElement).value).toBe('every');

    await router.push('/topics');
    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/stories/story-1');
    expect(question()?.textContent).toContain('Unsaved changes');
  });
});

describe('unsaved story edits', () => {
  it('asks before an edition link drops them', async () => {
    api.list.mockResolvedValue(
      ok([option('kept-clothes-uz', { language: 'uz', translationKey: 'kept-clothes' })] as never),
    );
    const { router } = await open();
    await wrapper!.get('#title').setValue('Edited title');

    await wrapper!.get('a[href="/stories/kept-clothes-uz"]').trigger('click');
    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/stories/story-1');
    await answer('Continue editing');
    expect((wrapper!.get('#title').element as HTMLInputElement).value).toBe('Edited title');
  });

  it('asks before Cancel throws them away', async () => {
    await open();
    await wrapper!.get('#title').setValue('Edited title');
    await button(wrapper!, 'Cancel').trigger('click');
    await flushPromises();
    await answer('Go back');
    expect((wrapper!.get('#title').element as HTMLInputElement).value).toBe('Edited title');

    await button(wrapper!, 'Cancel').trigger('click');
    await flushPromises();
    await answer('Discard changes');
    expect((wrapper!.get('#title').element as HTMLInputElement).value).toBe('Clothes we keep');
  });

  it('keeps focus on Save through the save', async () => {
    let settle!: (value: ReturnType<typeof refused>) => void;
    vi.spyOn(blogApi, 'update').mockReturnValue(new Promise((resolve) => (settle = resolve)));
    await open();
    await wrapper!.get('#title').setValue('Edited title');
    const save = button(wrapper!, 'Save');
    (save.element as HTMLButtonElement).focus();
    await save.trigger('click');
    await nextTick();

    expect(wrapper!.get('#title').element.closest('fieldset[disabled]')).not.toBeNull();
    expect(save.element.closest('fieldset[disabled]')).toBeNull();
    expect(save.attributes('disabled')).toBeUndefined();
    expect(save.attributes('aria-disabled')).toBe('true');
    expect(document.activeElement).toBe(save.element);
    settle(refused(503));
  });
});

describe('a story saved elsewhere meanwhile', () => {
  const theirs = story({ intro: 'Their intro.', translationKey: 'kept-clothes' }, 4);

  async function conflict() {
    const update = vi.spyOn(blogApi, 'update').mockResolvedValueOnce(refused(409, 'The story was saved elsewhere.'));
    await open();
    await wrapper!.get('#title').setValue('My title');
    api.get.mockResolvedValue(ok(theirs));
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    return update;
  }

  it('keeps mine on their revision, with what I did not change taken from them', async () => {
    const update = await conflict();
    expect((wrapper!.get('#title').element as HTMLInputElement).value).toBe('My title');
    expect(wrapper!.text()).toContain('Someone else saved this story: revision 4');

    const mine = story({ title: 'My title', intro: 'Their intro.', translationKey: 'kept-clothes' }, 5);
    update.mockResolvedValueOnce(ok(mine));
    api.get.mockResolvedValue(ok(mine));
    await button(wrapper!, 'Keep mine').trigger('click');
    await flushPromises();

    expect(saved(update)).toMatchObject({
      expectedRevision: 4,
      title: 'My title',
      intro: 'Their intro.',
      translationKey: 'kept-clothes',
    });
    expect(wrapper!.text()).not.toContain('Someone else saved');
    expect(wrapper!.text()).toContain('All changes saved');
  });

  it('takes theirs and drops mine', async () => {
    const update = await conflict();
    await button(wrapper!, 'Take theirs').trigger('click');
    await flushPromises();
    expect(question()?.textContent).toContain('What you typed is lost.');
    await answer('Take theirs');
    expect((wrapper!.get('#title').element as HTMLInputElement).value).toBe('Clothes we keep');
    expect((wrapper!.get('#intro').element as HTMLTextAreaElement).value).toBe('Their intro.');
    expect(update).toHaveBeenCalledOnce();
  });

  it('shows the API’s reason when the revision is not what stands in the way', async () => {
    vi.spyOn(blogApi, 'update').mockResolvedValue(refused(409, 'Another story already uses ‘socks’.'));
    await open();
    await wrapper!.get('#slug').setValue('socks');
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(useBlogStore().error.value).toBe('Another story already uses ‘socks’.');
    expect(wrapper!.text()).not.toContain('Keep mine');
  });

  it('opens the current version when a publishing act meets it', async () => {
    vi.spyOn(blogApi, 'publish').mockResolvedValue(refused(409, 'The story changed.'));
    await open();
    api.get.mockResolvedValue(ok(theirs));
    await button(wrapper!, 'Publish now').trigger('click');
    await flushPromises();
    await answer('Publish now');
    expect((wrapper!.get('#intro').element as HTMLTextAreaElement).value).toBe('Their intro.');
    expect(useBlogStore().error.value).toContain('Its current version is open now');
  });
});

describe('a save whose answer was lost', () => {
  const press = async (label: string) => {
    await button(wrapper!, label).trigger('click');
    await flushPromises();
  };

  it('is settled by the next one, not shown as another person’s', async () => {
    const update = vi.spyOn(blogApi, 'update').mockResolvedValueOnce(unanswered());
    await open();
    await wrapper!.get('#title').setValue('My title');
    await press('Save');
    expect(wrapper!.text()).toContain('Unsaved changes');

    update.mockResolvedValueOnce(refused(409, 'The story was saved elsewhere.'));
    api.get.mockResolvedValue(ok(story({ title: 'My title' }, 4)));
    await press('Save');
    expect(wrapper!.text()).not.toContain('Someone else saved');
    expect(wrapper!.text()).toContain('All changes saved');
    expect(useBlogStore().notice.value).toBe('Story saved.');
  });

  /** Opens a new story and sends its first save, which brings no answer back. */
  async function createUnheard() {
    const create = vi.spyOn(blogApi, 'create').mockResolvedValue(unanswered());
    ({ wrapper } = await mountPage('/stories/new', '/stories/new', StoryEditorPage));
    await wrapper.get('#title').setValue('Clothes we keep');
    await press('Save');
    const [sent] = create.mock.lastCall!;
    const made = story({}, 1);
    return { create, made: { ...made, document: { ...made.document, ...sent } } };
  }

  it('of a new story opens the story it made instead of making another', async () => {
    const { create, made } = await createUnheard();
    api.list.mockResolvedValue(ok([{ id: made.id, slug: made.document.slug }] as never));
    api.get.mockResolvedValue(ok(made));
    const update = vi.spyOn(blogApi, 'update').mockImplementation(async (_id, input) => {
      const next = { ...made, revision: 2, document: { ...made.document, ...input } };
      api.get.mockResolvedValue(ok(next));
      return ok(next);
    });
    await wrapper!.get('#title').setValue('Clothes we still keep');
    await press('Save');
    expect(create).toHaveBeenCalledOnce();
    expect(update).toHaveBeenCalledExactlyOnceWith(
      made.id,
      expect.objectContaining({ title: 'Clothes we still keep', expectedRevision: 1 }),
    );
  });

  it('of a new story is sent again when another story holds the address', async () => {
    const { create } = await createUnheard();
    api.list.mockResolvedValue(ok([{ id: 'other', slug: 'clothes-we-keep' }] as never));
    api.get.mockResolvedValue(ok(story({ title: 'Another story', slug: 'clothes-we-keep' })));
    create.mockResolvedValueOnce(refused(409, 'Another story already uses this address.'));
    await press('Save');
    expect(create).toHaveBeenCalledTimes(2);
    expect(useBlogStore().error.value).toBe('Another story already uses this address.');
    expect((wrapper!.get('#title').element as HTMLInputElement).value).toBe('Clothes we keep');
  });
});

describe('their new section that may be a rewrite of mine', () => {
  const section = (heading: string) => ({ heading, paragraphs: [heading], list: null, sourceIndexes: null });

  it('stands beside mine, and nothing is saved until a person has looked', async () => {
    const update = vi.spyOn(blogApi, 'update').mockResolvedValueOnce(refused(409, 'The story was saved elsewhere.'));
    await open();
    await wrapper!.get('input[aria-label="Section heading"]').setValue('My reason');
    api.get.mockResolvedValue(ok(story({ sections: [section('Silk')] }, 4)));
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(wrapper!.text()).toContain('Theirs may be a rewrite of what you changed: section “Silk”.');

    await button(wrapper!, 'Keep mine').trigger('click');
    await flushPromises();
    expect(update).toHaveBeenCalledOnce();
    expect(useBlogStore().notice.value).toContain('nothing is saved yet');
    const headings = wrapper!.findAll('input[aria-label="Section heading"]');
    expect(headings.map((input) => (input.element as HTMLInputElement).value).sort()).toEqual(['My reason', 'Silk']);

    update.mockResolvedValueOnce(refused(503));
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(saved(update)).toMatchObject({ expectedRevision: 4, sections: [{}, {}] });
  });
});

describe('a person who may only read', () => {
  it('sees the story with every change off, and why', async () => {
    const update = vi.spyOn(blogApi, 'update');
    ({ wrapper } = await mountPage('/stories/story-1', '/stories/:id', StoryEditorPage, { permissions: [] }));
    const reason = 'Only people with editing access can do this.';
    expect(wrapper.text()).toContain(reason);
    expect(wrapper.get('#title').element.closest('fieldset')!.disabled).toBe(true);
    for (const label of ['Save', 'O‘zbekcha create edition']) {
      expect(button(wrapper, label).attributes('aria-disabled')).toBe('true');
      expect(button(wrapper, label).text()).toContain(reason);
    }
    await button(wrapper, 'Save').trigger('click');
    expect(update).not.toHaveBeenCalled();
  });
});

describe('publishing acts', () => {
  it('asks before a live story leaves the site', async () => {
    const archive = vi.spyOn(blogApi, 'archive').mockResolvedValue(refused(503));
    const unpublish = vi.spyOn(blogApi, 'unpublish').mockResolvedValue(refused(503));
    await open(story({ status: 'published' }));

    await button(wrapper!, 'Archive').trigger('click');
    await flushPromises();
    expect(question()?.textContent).toContain('Its page leaves the site at once.');
    await answer('Go back');
    expect(archive).not.toHaveBeenCalled();

    await button(wrapper!, 'Move to draft').trigger('click');
    await flushPromises();
    await answer('Move to draft');
    expect(unpublish).toHaveBeenCalledWith('story-1', 3);
  });

  it('does not offer to schedule a live story, and says why', async () => {
    await open(story({ status: 'published' }));
    expect(wrapper!.get('#when').attributes('disabled')).toBeDefined();
    expect(button(wrapper!, 'Schedule').attributes('aria-disabled')).toBe('true');
    expect(wrapper!.text()).toContain('The story is live. Move it to draft before scheduling it');
  });

  it('reads the schedule in Tashkent time wherever the browser is', async () => {
    vi.stubEnv('TZ', 'Europe/London');
    const schedule = vi.spyOn(blogApi, 'schedule').mockResolvedValue(refused(503));
    await open();
    await wrapper!.get('#when').setValue('2027-01-10T10:00');
    await button(wrapper!, 'Schedule').trigger('click');
    await flushPromises();
    expect(question()?.textContent).toContain('10 Jan 2027, 10:00');
    await answer('Schedule');
    expect(schedule).toHaveBeenCalledWith('story-1', 3, '2027-01-10T05:00:00.000Z');
  });

  it('brings an archived story back as a draft', async () => {
    const unpublish = vi.spyOn(blogApi, 'unpublish').mockResolvedValue(refused(503));
    await open(story({ status: 'archived' }));
    await button(wrapper!, 'Move to draft').trigger('click');
    await flushPromises();
    expect(unpublish).toHaveBeenCalledOnce();
  });

  it('explains why an archived story of a deleted topic cannot come back', async () => {
    await open(story({ status: 'archived', topic: 'gone' }));
    expect(button(wrapper!, 'Move to draft').attributes('aria-disabled')).toBe('true');
    expect(wrapper!.text()).toContain('The topic “gone” was deleted.');
  });

  it('shows why a scheduled story will not go live', async () => {
    await open({
      ...story({ status: 'scheduled', publishAt: '2027-01-10T05:00:00Z' }),
      scheduleRefusal: 'Before publishing, add: introduction.',
    });
    expect(wrapper!.get('[role="alert"]').text()).toContain('Before publishing, add: introduction.');
  });
});

describe('a slow history', () => {
  beforeEach(() => {
    api.revisions.mockReturnValue(new Promise(() => {}));
  });

  it('does not hold a new story’s address after its first save', async () => {
    const created = { ...story(), id: 'new-1' };
    vi.spyOn(blogApi, 'create').mockResolvedValue(ok(created));
    api.get.mockResolvedValue(ok(created));
    const mounted = await mountPage('/stories/new', '/stories/new', StoryEditorPage);
    wrapper = mounted.wrapper;
    await wrapper.get('#title').setValue('Clothes we keep');
    await button(wrapper, 'Save').trigger('click');
    await flushPromises();
    expect(mounted.router.currentRoute.value.path).toBe('/stories/new-1');
  });

  it('does not hold the fields of a story that opens', async () => {
    await open();
    expect((wrapper!.get('#title').element as HTMLInputElement).value).toBe('Clothes we keep');
    expect(wrapper!.get('#title').element.closest('fieldset[disabled]')).toBeNull();
  });
});

describe('a topic made after this tab opened', () => {
  it('does not stop a save', async () => {
    const update = vi.spyOn(blogApi, 'update').mockResolvedValue(refused(503));
    await open(story({ topic: 'fresh' }));
    await wrapper!.get('#title').setValue('Edited');
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(update).toHaveBeenCalledOnce();
  });

  it('is read when a story names it, and by Refresh', async () => {
    await useBlogStore().loadTopics();
    api.topics.mockClear();
    api.topics.mockResolvedValue(ok([topic('cloth'), topic('fresh')]));
    await open(story({ topic: 'fresh' }));
    expect(useBlogStore().topicKeys.value).toContain('fresh');

    api.topics.mockClear();
    await button(wrapper!, 'Refresh').trigger('click');
    await flushPromises();
    expect(api.topics).toHaveBeenCalledOnce();
  });
});

describe('what the API would refuse', () => {
  it('keeps an Atlas story in Uzbek from being saved, and says why', async () => {
    const update = vi.spyOn(blogApi, 'update');
    await open(story({ publication: 'atlas', language: 'uz' }));
    await wrapper!.get('#title').setValue('Edited title');
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(update).not.toHaveBeenCalled();
    expect(wrapper!.text()).toContain('Atlas and Wear have English pages only.');
  });

  it('offers no other edition of an Atlas story', async () => {
    await open(story({ publication: 'atlas' }));
    expect(wrapper!.text()).not.toContain('create edition');
    expect(wrapper!.text()).toContain('so there are no editions to create');
  });

  it('says what a new address does to a live story', async () => {
    await open();
    expect(wrapper!.find('#slug-rename').exists()).toBe(false);
    wrapper!.unmount();
    await open(story({ status: 'published' }));
    expect(wrapper!.get('#slug-rename').text()).toContain('the old one redirects to it');
  });
});

describe('what a story links to', () => {
  const related = () =>
    wrapper!
      .findAllComponents({ name: 'MarketingSelect' })
      .find((select) => select.props('label') === 'Related story 1')!
      .props('options') as { value: string; label: string }[];

  it('offers only the stories the site shows beside it, and marks a chosen one it hides', async () => {
    api.list.mockResolvedValue(
      ok([
        option('live'),
        option('draft', { status: 'draft' }),
        option('atlas', { publication: 'atlas' }),
        option('uz', { language: 'uz' }),
      ] as never),
    );
    await open(story({ relatedSlugs: ['draft'] }));
    expect(related()).toEqual([
      { value: '', label: '—' },
      { value: 'live', label: 'live' },
      { value: 'draft', label: 'draft (not shown on the site)' },
    ]);
  });

  it('shows the cover in a web copy that fits its place', async () => {
    const sha = 'a'.repeat(64);
    await open(story({ cover: { mediaSha256: sha, alt: 'A', caption: 'A', cardClass: null } }));
    expect(wrapper!.find(`img[src="/media/${sha}/preview/900"]`).exists()).toBe(true);
  });

  it('says when a list could not load, and loads it again', async () => {
    api.catalogue.mockResolvedValueOnce(refused(503));
    await open();
    expect(wrapper!.text()).toContain('The catalogue could not load.');
    await button(wrapper!, 'Retry').trigger('click');
    await flushPromises();
    expect(wrapper!.text()).not.toContain('The catalogue could not load.');
  });

  it('reads the story, its history and the libraries together', async () => {
    api.get.mockReturnValue(new Promise(() => {}));
    ({ wrapper } = await mountPage('/stories/story-1', '/stories/:id', StoryEditorPage));
    expect(api.revisions).toHaveBeenCalledOnce();
    expect(api.media).toHaveBeenCalledOnce();
    expect(api.list).toHaveBeenCalledOnce();
  });

  it('names the story’s parts and acts in plain English', async () => {
    api.topics.mockResolvedValue(ok([topic('cloth')]));
    await open();
    expect(wrapper!.get('#sections').text()).toBe('Sections');
    expect(button(wrapper!, 'Section')).toBeTruthy();
    expect(button(wrapper!, 'Schedule')).toBeTruthy();
  });
});
