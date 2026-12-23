import { flushPromises, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { useBlogStore } from '../src/application/blog';
import type { MediaView, SiteSettings } from '../src/domain/blog/BlogModels';
import { blogApi } from '../src/integration/blog';
import SettingsPage from '../src/presentation/blog/SettingsPage.vue';
import {
  answer,
  button,
  mountPage,
  ok,
  option,
  question,
  refused,
  stubBlogApi,
  unanswered,
} from './helpers/EditorialPage';

let wrapper: VueWrapper | undefined;
let api: ReturnType<typeof stubBlogApi>;

const image = (letter: string): MediaView => ({
  sha256: letter.repeat(64),
  fileName: `${letter}.png`,
  contentType: 'image/png',
  byteLength: 10,
  width: 4,
  height: 3,
  url: `/media/${letter.repeat(64)}`,
  previewUrl: null,
});
const stored: SiteSettings = {
  title: 'Ocharo',
  eyebrow: '',
  mastheadDescription: '',
  homeTitle: '',
  homeDescription: '',
  footerTagline: '',
  editionNote: '',
  baseUrl: null,
  noIndex: true,
  featuredSlug: null,
  logoSha256: null,
  heroSha256: image('a').sha256,
  heroAlt: 'A chapan on a chair',
  bandSha256: null,
  bandAlt: '',
  links: [],
};
const envelope = (revision: number, changes: Partial<SiteSettings> = {}) =>
  ok({ revision, settings: structuredClone({ ...stored, ...changes }) });

beforeEach(() => {
  api = stubBlogApi();
  api.media.mockResolvedValue(ok([image('a'), image('b')]));
  useBlogStore().error.value = null;
});
afterEach(() => {
  wrapper?.unmount();
  wrapper = undefined;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

async function open() {
  const read = vi.spyOn(blogApi, 'settings').mockImplementation(async () => envelope(2));
  const mounted = await mountPage('/settings', '/settings', SettingsPage);
  wrapper = mounted.wrapper;
  return { ...mounted, read };
}
const valueOf = (selector: string) => (wrapper!.get(selector).element as HTMLInputElement).value;

describe('site images', () => {
  it('shows the library as pictures', async () => {
    await open();
    await wrapper!.get('#hero').trigger('click');
    await vi.waitFor(() =>
      expect(
        [...document.querySelectorAll('[role="option"] img')].map((picture) => picture.getAttribute('src')),
      ).toEqual([image('a'), image('b')].map(({ sha256 }) => `/media/${sha256}/preview/480`)),
    );
  });

  it('asks for a new description when another image is chosen', async () => {
    const save = vi.spyOn(blogApi, 'saveSettings').mockResolvedValue(refused(503));
    await open();
    wrapper!
      .findAllComponents({ name: 'MediaPicker' })
      .find((picker) => picker.props('id') === 'hero')!
      .vm.$emit('update:modelValue', image('b').sha256);
    await flushPromises();
    expect(valueOf('#hero-alt')).toBe('');

    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(save).not.toHaveBeenCalled();
    expect(wrapper!.text()).toContain('Describe the hero image.');

    await wrapper!.get('#hero-alt').setValue('A coat on a rail');
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(save).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({ heroSha256: image('b').sha256, heroAlt: 'A coat on a rail' }),
      2,
    );
  });

  it('selects an uploaded image and says so', async () => {
    vi.spyOn(blogApi, 'upload').mockResolvedValue(ok(image('c')));
    await open();
    const input = wrapper!.get('#logo').element.closest('div.flex')!.querySelector('input[type="file"]')!;
    Object.defineProperty(input, 'files', { value: [new File(['x'], 'c.png', { type: 'image/png' })] });
    input.dispatchEvent(new Event('change'));
    await flushPromises();
    expect(wrapper!.get('#logo').text()).toContain('c.png');
    expect(useBlogStore().notice.value).toContain('“c.png” is uploaded and selected.');
  });
});

describe('a photo that is too large', () => {
  it('is refused before it is sent, with the limit', async () => {
    const upload = vi.spyOn(blogApi, 'upload');
    await open();
    const input = wrapper!.get('#logo').element.closest('div.flex')!.querySelector('input[type="file"]')!;
    const file = new File(['x'], 'big.png', { type: 'image/png' });
    Object.defineProperty(file, 'size', { value: 24 * 1024 * 1024 });
    Object.defineProperty(input, 'files', { value: [file] });
    input.dispatchEvent(new Event('change'));
    await flushPromises();
    expect(upload).not.toHaveBeenCalled();
    expect(useBlogStore().error.value).toBe('“big.png” is 24 MB. The library takes no photo over 20 MB.');
  });
});

describe('unsaved settings', () => {
  it('asks before leaving', async () => {
    const { router } = await open();
    await wrapper!.get('#t').setValue('Ocharo Journal');
    await router.push('/');
    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/settings');
    await answer('Continue editing');
    expect(valueOf('#t')).toBe('Ocharo Journal');
  });

  it('keeps mine over settings saved elsewhere', async () => {
    const save = vi
      .spyOn(blogApi, 'saveSettings')
      .mockResolvedValueOnce(refused(409, 'Settings were saved elsewhere.'));
    const { read } = await open();
    await wrapper!.get('#t').setValue('Ocharo Journal');
    read.mockResolvedValue(envelope(3, { homeTitle: 'Their title' }));
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(wrapper!.text()).toContain('Someone else saved the site settings');

    save.mockResolvedValueOnce(envelope(4));
    await button(wrapper!, 'Keep mine').trigger('click');
    await flushPromises();
    expect(save).toHaveBeenLastCalledWith(
      expect.objectContaining({ title: 'Ocharo Journal', homeTitle: 'Their title' }),
      3,
    );
  });

  it('settles a save whose answer was lost with the next one', async () => {
    const save = vi.spyOn(blogApi, 'saveSettings').mockResolvedValueOnce(unanswered());
    const { read } = await open();
    await wrapper!.get('#t').setValue('Ocharo Journal');
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    save.mockResolvedValueOnce(refused(409, 'Settings were saved elsewhere.'));
    read.mockResolvedValue(envelope(3, { title: 'Ocharo Journal' }));
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(wrapper!.text()).not.toContain('Someone else saved');
    expect(button(wrapper!, 'Save').text()).toContain('All changes saved');
    expect(useBlogStore().notice.value).toBe('Site settings saved.');
  });

  it('shows the write’s own answer when the settings cannot be read again', async () => {
    vi.spyOn(blogApi, 'saveSettings').mockResolvedValue(envelope(3, { title: 'Ocharo Journal' }));
    const { read } = await open();
    await wrapper!.get('#t').setValue('Ocharo Journal');
    read.mockResolvedValue(refused(503));
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(useBlogStore().error.value).toBeNull();
    expect(button(wrapper!, 'Save').text()).toContain('All changes saved');
  });

  it('takes theirs once the loss is confirmed', async () => {
    vi.spyOn(blogApi, 'saveSettings').mockResolvedValue(refused(409, 'Settings were saved elsewhere.'));
    const { read } = await open();
    await wrapper!.get('#t').setValue('Ocharo Journal');
    read.mockResolvedValue(envelope(3, { title: 'Their title' }));
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(wrapper!.text()).toContain('You both changed: site name.');
    await button(wrapper!, 'Take theirs').trigger('click');
    await flushPromises();
    expect(valueOf('#t')).toBe('Ocharo Journal');
    await answer('Take theirs');
    expect(valueOf('#t')).toBe('Their title');
  });

  it('reads a text typed and removed again as no change', async () => {
    await open();
    await wrapper!.get('#base').setValue('x');
    await wrapper!.get('#base').setValue('');
    expect(button(wrapper!, 'Save').text()).toContain('All changes saved');
  });

  it('are not saved by an editor without approval access', async () => {
    const save = vi.spyOn(blogApi, 'saveSettings');
    vi.spyOn(blogApi, 'settings').mockImplementation(async () => envelope(2));
    ({ wrapper } = await mountPage('/settings', '/settings', SettingsPage, { permissions: ['editorial:edit'] }));
    expect(wrapper.get('#t').element.closest('fieldset')!.disabled).toBe(true);
    await button(wrapper, 'Save').trigger('click');
    await flushPromises();
    expect(save).not.toHaveBeenCalled();
    expect(wrapper.text()).toContain('Only people with approval access');
  });

  it('asks before search engines may index the site', async () => {
    const save = vi.spyOn(blogApi, 'saveSettings').mockResolvedValue(refused(503));
    await open();
    await wrapper!.get('input[type="checkbox"]').setValue(false);
    await button(wrapper!, 'Save').trigger('click');
    await flushPromises();
    expect(question()?.textContent).toContain('Let search engines index the site?');
    await answer('Go back');
    expect(save).not.toHaveBeenCalled();
  });
});

describe('the static site', () => {
  const zip = () => button(wrapper!, 'Static site (ZIP)');

  it('says when another export is built, and offers it again', async () => {
    const download = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:site');
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});
    const exportSite = vi
      .spyOn(blogApi, 'exportSite')
      .mockResolvedValueOnce(refused(429, 'Another export is being built. Try again in a minute.'));
    await open();
    await zip().trigger('click');
    await flushPromises();
    expect(wrapper!.text()).toContain('Another export is being built. Try again in a minute.');
    expect(download).not.toHaveBeenCalled();

    exportSite.mockResolvedValueOnce(ok(new Blob(['zip'])));
    await button(wrapper!, 'Retry').trigger('click');
    await flushPromises();
    expect(download).toHaveBeenCalledOnce();
    expect(wrapper!.text()).not.toContain('Another export is being built');
  });

  it('is asked for once while it is built', async () => {
    const exportSite = vi.spyOn(blogApi, 'exportSite').mockReturnValue(new Promise(() => {}));
    await open();
    await zip().trigger('click');
    await zip().trigger('click');
    expect(exportSite).toHaveBeenCalledOnce();
  });
});

describe('the featured story', () => {
  it('offers the stories the home page can feature, from one request', async () => {
    api.list.mockResolvedValue(ok([option('kept-clothes')] as never));
    await open();
    expect(api.list).toHaveBeenCalledExactlyOnceWith({ status: 'published', publication: 'blog', language: 'en' });
    expect(wrapper!.findComponent({ name: 'MarketingSelect' }).props('options')).toEqual([
      { value: '', label: 'Latest' },
      { value: 'kept-clothes', label: 'kept-clothes' },
    ]);
  });

  it('labels the page in plain English', async () => {
    await open();
    expect(wrapper!.get('#launch').text()).toBe('Launch');
    expect(wrapper!.findAll('button').filter((candidate) => candidate.text() === 'Upload')).toHaveLength(3);
  });
});
