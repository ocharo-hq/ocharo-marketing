import { flushPromises, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { useBlogStore } from '../src/application/blog';
import type { TopicDocument } from '../src/domain/blog/BlogModels';
import { blogApi } from '../src/integration/blog';
import TopicsPage from '../src/presentation/blog/TopicsPage.vue';
import { answer, mountPage, ok, question, refused, stubBlogApi, topic, unanswered } from './helpers/EditorialPage';

let wrapper: VueWrapper | undefined;
let api: ReturnType<typeof stubBlogApi>;

beforeEach(() => {
  api = stubBlogApi();
  useBlogStore().error.value = null;
  useBlogStore().topics.value = [];
});
afterEach(() => {
  wrapper?.unmount();
  wrapper = undefined;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

async function open(topics: TopicDocument[]) {
  api.topics.mockResolvedValue(ok(topics));
  const mounted = await mountPage('/topics', '/topics', TopicsPage);
  wrapper = mounted.wrapper;
  return mounted;
}
const row = (index: number) => wrapper!.findAll('li.panel')[index]!;
const field = (index: number, name: string) => row(index).get(`input[id$="-${name}"]`);
const valueOf = (index: number, name: string) => (field(index, name).element as HTMLInputElement).value;
/** Presses a row's button and waits for what it starts. */
async function press(index: number, label: string) {
  const buttons = row(index).findAll('button');
  await buttons
    .find((button) => button.text().startsWith(label) || button.attributes('aria-label') === label)!
    .trigger('click');
  await flushPromises();
}

describe('saving topics', () => {
  it('sends the revision a row was read at and keeps another row’s edits', async () => {
    const cloth = topic('cloth', 4);
    const save = vi
      .spyOn(blogApi, 'saveTopic')
      .mockImplementation(async (sent) => ok({ ...sent, revision: sent.revision + 1 }));
    await open([cloth, topic('dye', 2)]);
    await field(0, 'name').setValue('Cloth and yarn');
    await field(1, 'name').setValue('Dyes we use');

    api.topics.mockResolvedValue(ok([{ ...cloth, name: 'Cloth and yarn', revision: 5 }, topic('dye', 2)]));
    await press(0, 'Save');

    expect(save).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ key: 'cloth', revision: 4 }));
    expect(valueOf(1, 'name')).toBe('Dyes we use');
    expect(row(0).text()).not.toContain('Unsaved changes');
    expect(row(1).text()).toContain('Unsaved changes');

    await field(0, 'name').setValue('Cloth');
    await press(0, 'Save');
    expect(save).toHaveBeenLastCalledWith(expect.objectContaining({ key: 'cloth', revision: 5 }));
  });

  it('creates a topic from revision 0 and refuses a key that is taken', async () => {
    const save = vi.spyOn(blogApi, 'saveTopic').mockResolvedValue(refused(503));
    await open([topic('art')]);
    await wrapper!.get('button.btn-primary').trigger('click');
    await field(1, 'name').setValue('Art and craft');
    await field(1, 'short').setValue('Craft');
    await field(1, 'key').setValue('art');
    expect(field(1, 'key').attributes('disabled')).toBeUndefined();

    await press(1, 'Save');
    expect(save).not.toHaveBeenCalled();
    expect(useBlogStore().error.value).toContain('“art” already exists');

    await field(1, 'key').setValue('art-craft');
    await press(1, 'Save');
    expect(save).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ key: 'art-craft', revision: 0 }));
  });

  it('says a topic is saved when only the list could not refresh', async () => {
    await open([topic('cloth')]);
    vi.spyOn(blogApi, 'saveTopic').mockResolvedValue(ok(topic('cloth', 2, { name: 'Cloth and yarn' })));
    api.topics.mockResolvedValue(refused(503));
    await field(0, 'name').setValue('Cloth and yarn');
    await press(0, 'Save');
    expect(useBlogStore().error.value).toContain('“Cloth and yarn” is saved, but the list could not refresh');
    expect(row(0).text()).not.toContain('Unsaved changes');
  });
});

describe('a topic save whose answer was lost', () => {
  /** Adds a topic whose first save brings no answer back though the API stored it. */
  async function addUnheard() {
    const save = vi.spyOn(blogApi, 'saveTopic').mockResolvedValueOnce(unanswered());
    await open([topic('cloth')]);
    await wrapper!.get('button.btn-primary').trigger('click');
    for (const name of ['name', 'short', 'key']) await field(1, name).setValue('silk');
    await press(1, 'Save');
    api.topics.mockResolvedValue(ok([topic('cloth'), topic('silk', 1, { sortOrder: 1 })]));
    return save;
  }
  const rowCount = () => wrapper!.findAll('li.panel').length;

  it('is taken over by the next save, with no second topic', async () => {
    const save = await addUnheard();
    await press(1, 'Save');
    expect(save).toHaveBeenCalledOnce();
    expect(rowCount()).toBe(2);
    expect(row(1).text()).not.toMatch(/New topic|Unsaved changes|Someone else/);
    expect(useBlogStore().error.value).toBeNull();
    expect(useBlogStore().notice.value).toBe('Topic “silk” saved.');
  });

  it('is taken over by a list read for another topic, too', async () => {
    const save = await addUnheard();
    save.mockResolvedValueOnce(ok(topic('cloth', 2, { name: 'Cloth and yarn' })));
    await field(0, 'name').setValue('Cloth and yarn');
    await press(0, 'Save');
    expect(rowCount()).toBe(2);
    expect(row(1).text()).not.toContain('New topic');
  });

  it('saves what was typed since under the key it was stored with', async () => {
    const save = await addUnheard();
    save.mockImplementation(async (sent) => ok({ ...sent, revision: sent.revision + 1 }));
    await field(1, 'key').setValue('silks');
    await field(1, 'name').setValue('Silks');
    await press(1, 'Save');
    expect(save).toHaveBeenLastCalledWith(expect.objectContaining({ key: 'silk', name: 'Silks', revision: 1 }));
    expect(save).toHaveBeenCalledTimes(2);
    expect(rowCount()).toBe(2);
    expect(useBlogStore().notice.value).toContain('saved under the key “silk”');
  });

  it('of a stored topic is not shown as another person’s', async () => {
    const save = vi.spyOn(blogApi, 'saveTopic').mockResolvedValueOnce(unanswered());
    await open([topic('cloth', 4)]);
    await field(0, 'name').setValue('Cloth and yarn');
    await press(0, 'Save');
    save.mockResolvedValueOnce(refused(409, 'The topic was saved elsewhere.'));
    api.topics.mockResolvedValue(ok([topic('cloth', 5, { name: 'Cloth and yarn' })]));
    await press(0, 'Save');
    expect(row(0).text()).not.toMatch(/Someone else|Unsaved changes/);
    expect(useBlogStore().notice.value).toBe('Topic “Cloth and yarn” saved.');
  });

  it('is refused when another person holds the key', async () => {
    const save = await addUnheard();
    api.topics.mockResolvedValue(ok([topic('cloth'), topic('silk', 3, { name: 'Their silk' })]));
    save.mockResolvedValueOnce(refused(409, 'The topic exists.'));
    await press(1, 'Save');
    expect(useBlogStore().error.value).toContain('“silk” already exists');
    const names = wrapper!.findAll('input[id$="-name"]').map((input) => (input.element as HTMLInputElement).value);
    expect(names).toEqual(expect.arrayContaining(['silk', 'Their silk']));
  });
});

describe('a topic saved elsewhere meanwhile', () => {
  const theirs = topic('cloth', 7, { short: 'Fabric' });

  async function conflict(stored: TopicDocument[]) {
    const save = vi.spyOn(blogApi, 'saveTopic').mockResolvedValueOnce(refused(409, 'The topic was saved elsewhere.'));
    await open([topic('cloth', 4)]);
    await field(0, 'name').setValue('My name');
    api.topics.mockResolvedValue(ok(stored));
    await press(0, 'Save');
    return save;
  }

  it('keeps mine on their revision', async () => {
    const save = await conflict([theirs]);
    expect(valueOf(0, 'name')).toBe('My name');
    expect(row(0).text()).toContain('Someone else saved this topic');
    save.mockImplementation(async (sent) => ok({ ...sent, revision: 8 }));
    await press(0, 'Keep mine');
    expect(save).toHaveBeenLastCalledWith(expect.objectContaining({ revision: 7, name: 'My name', short: 'Fabric' }));
  });

  it('names what both changed', async () => {
    await conflict([topic('cloth', 7, { name: 'Their name' })]);
    expect(row(0).text()).toContain('You both changed: name.');
  });

  it('keeps the language they added beside mine', async () => {
    const uz = { name: 'Mato', short: 'Mato', description: '' };
    const save = vi.spyOn(blogApi, 'saveTopic').mockResolvedValueOnce(refused(409, 'The topic was saved elsewhere.'));
    await open([topic('cloth', 4, { translations: { uz } })]);
    await field(0, 'uz-name').setValue('Gazlama');
    const ru = { name: 'Ткани', short: 'Ткани', description: 'О тканях' };
    api.topics.mockResolvedValue(ok([topic('cloth', 5, { translations: { uz, ru } })]));
    await press(0, 'Save');
    expect(row(0).text()).toContain('Keep mine keeps both.');
    save.mockImplementation(async (sent) => ok({ ...sent, revision: 6 }));
    await press(0, 'Keep mine');
    expect(save.mock.lastCall![0].translations).toEqual({ uz: { ...uz, name: 'Gazlama' }, ru });
  });

  it('takes theirs once the loss is confirmed', async () => {
    const save = await conflict([theirs]);
    await press(0, 'Take theirs');
    expect(valueOf(0, 'name')).toBe('My name');
    await answer('Take theirs');
    expect([valueOf(0, 'name'), valueOf(0, 'short')]).toEqual(['cloth', 'Fabric']);
    expect(save).toHaveBeenCalledOnce();
  });

  it('creates a topic again that someone deleted', async () => {
    const save = await conflict([]);
    expect(row(0).text()).toContain('Someone else deleted this topic');
    save.mockImplementation(async (sent) => ok({ ...sent, revision: 1 }));
    await press(0, 'Keep mine');
    expect(save).toHaveBeenLastCalledWith(expect.objectContaining({ key: 'cloth', revision: 0, name: 'My name' }));
  });
});

describe('a topic the API would not keep whole', () => {
  it('asks for the name a translation needs', async () => {
    const save = vi.spyOn(blogApi, 'saveTopic').mockResolvedValue(refused(503));
    await open([topic('cloth')]);
    await field(0, 'uz-description').setValue('Uzun tavsif');
    await press(0, 'Save');
    expect(save).not.toHaveBeenCalled();
    expect(useBlogStore().error.value).toContain('Uzbek name');
    await field(0, 'uz-name').setValue('Mato');
    await press(0, 'Save');
    expect(save).toHaveBeenCalledOnce();
  });
});

describe('an editor without approval access', () => {
  it('sees topic changes off, with the reason', async () => {
    const save = vi.spyOn(blogApi, 'saveTopic');
    api.topics.mockResolvedValue(ok([topic('cloth')]));
    ({ wrapper } = await mountPage('/topics', '/topics', TopicsPage, { permissions: ['editorial:edit'] }));
    expect(wrapper.text()).toContain('Only people with approval access');
    for (const name of ['name', 'short', 'uz-name']) {
      expect(field(0, name).attributes('readonly')).toBeDefined();
      expect(field(0, name).attributes('disabled')).toBeUndefined();
    }
    await press(0, 'Delete');
    expect(question()).toBeNull();
    await field(0, 'name').setValue('Edited');
    await press(0, 'Save');
    expect(save).not.toHaveBeenCalled();
  });
});

describe('losing topics', () => {
  it('asks before a delete and before leaving with unsaved rows', async () => {
    const remove = vi.spyOn(blogApi, 'deleteTopic').mockResolvedValue(refused(409, 'Move the stories first.'));
    const { router } = await open([topic('cloth')]);
    await press(0, 'Delete');
    expect(question()?.textContent).toContain('Delete the topic “cloth”?');
    await answer('Go back');
    expect(remove).not.toHaveBeenCalled();

    await press(0, 'Delete');
    await answer('Delete topic');
    expect(useBlogStore().error.value).toBe('Move the stories first.');

    await field(0, 'name').setValue('Edited');
    await router.push('/');
    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/topics');
    await answer('Continue editing');
    expect(valueOf(0, 'name')).toBe('Edited');
  });

  it('says when the topics could not load, and loads them again', async () => {
    api.topics.mockResolvedValue(refused(503));
    ({ wrapper } = await mountPage('/topics', '/topics', TopicsPage));
    expect(wrapper.text()).toContain('The topics could not load.');
    api.topics.mockResolvedValue(ok([topic('cloth')]));
    await wrapper
      .findAll('button')
      .find((button) => button.text() === 'Retry')!
      .trigger('click');
    await flushPromises();
    expect(wrapper.text()).not.toContain('could not load');
    expect(valueOf(0, 'name')).toBe('cloth');
  });
});
