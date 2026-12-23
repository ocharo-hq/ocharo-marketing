import { flushPromises, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiFailureFactory } from '@wod-sdk-beta/fe/foundation/http';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';
import { feedbackBus } from '@ocharomarketing/connect/Feedback';

import { assetsApi } from '../src/integration/assets';
import { press as pressWithin, settle } from './helpers/PlanningDesk';
import { choose } from './helpers/PostsDesk';
import {
  answer,
  asset,
  closePages,
  hasButton,
  openPage,
  press,
  product,
  productsDesk,
  question,
  workspace,
} from './helpers/ProductsDesk';

beforeEach(() => {
  vi.spyOn(feedbackBus, 'notify');
});
afterEach(closePages);

const many = <T>(count: number, build: (index: number) => T) => Array.from({ length: count }, (_, i) => build(i));
const MediaSearch = 'input[aria-label="Find an image"]';
const ScanText = 'textarea[aria-label="Source text to review"]';
const SourceNote = '[aria-label="Image source"]';

async function open(source = workspace()) {
  const desk = productsDesk(source);
  const page = await openPage('/products', desk);
  return { ...page, desk };
}

async function media(source = workspace()) {
  const page = await open(source);
  await press(page.wrapper, 'Images');
  return page;
}

async function chooseFile(wrapper: VueWrapper, file: File) {
  wrapper.getComponent({ name: 'MediaPicker' }).vm.$emit('files-change', { item: () => file });
  await flushPromises();
}

/** The file names on screen, in order. */
const names = (wrapper: VueWrapper) => wrapper.findAll('article img').map((item) => item.attributes('alt'));

/** Types a search and waits until the library answered it. */
async function find(wrapper: VueWrapper, term: string) {
  await wrapper.get(MediaSearch).setValue(term);
  await new Promise((resolve) => setTimeout(resolve, 300));
  await settle();
}

describe('media library', () => {
  it('searches the stored library by file name, not only what the workspace lists', async () => {
    const { wrapper } = await media(workspace({ assets: many(70, (i) => asset(i)) }));
    await find(wrapper, 'photo-69');
    expect(names(wrapper)).toEqual(['photo-69.png']);
    expect(vi.mocked(assetsApi.getAssetPage).mock.calls.at(-1)![0]).toMatchObject({
      pageNumber: 1,
      isArchived: false,
      searchText: 'photo-69',
    });
  });

  it('reads nothing before the tab opens', async () => {
    await open();
    expect(assetsApi.getAssetPage).not.toHaveBeenCalled();
  });

  it('says an empty library apart from a search that matches nothing', async () => {
    const empty = await media(workspace({ assets: [] }));
    expect(empty.wrapper.text()).toContain('No images yet');
    closePages();

    const { wrapper } = await media();
    await find(wrapper, 'nothing like this');
    expect(wrapper.text()).toContain('No image matches this search');
    expect(wrapper.text()).not.toContain('No images yet');
  });

  it('says a failed read failed, and reads again on request', async () => {
    const { wrapper } = await open();
    const read = vi.mocked(assetsApi.getAssetPage).getMockImplementation()!;
    vi.mocked(assetsApi.getAssetPage).mockResolvedValue(ResultExtensions.fail(ApiFailureFactory.create('transport')));
    await press(wrapper, 'Images');
    expect(wrapper.text()).toContain('The images are not available right now');
    expect(wrapper.text()).not.toContain('No images yet');
    vi.mocked(assetsApi.getAssetPage).mockImplementation(read);
    await press(wrapper, 'Retry');
    expect(names(wrapper)).toEqual(['photo-0.png']);
  });

  it('shows a long library a page at a time', async () => {
    const { wrapper } = await media(workspace({ assets: many(25, (i) => asset(i)) }));
    expect(wrapper.findAll('article')).toHaveLength(20);
    await press(wrapper, 'Show more');
    expect(wrapper.findAll('article')).toHaveLength(25);
    expect(hasButton(wrapper, 'Show more')).toBe(false);
  });

  it('archives an image, and asks before it deletes one', async () => {
    const archive = vi.spyOn(assetsApi, 'archiveAsset').mockResolvedValue(ResultExtensions.ok(asset(1)));
    const remove = vi.spyOn(assetsApi, 'deleteAsset').mockResolvedValue(ResultExtensions.ok(undefined as never));
    const { wrapper } = await media(workspace({ assets: [asset(0), asset(1)] }));
    await choose('Actions for photo-1.png', 'Archive');
    expect(archive).toHaveBeenCalledWith('asset-1');
    expect(names(wrapper)).toEqual(['photo-0.png']);

    await choose('Actions for photo-0.png', 'Delete…');
    expect(question()!.textContent).toContain('Delete this image?');
    expect(remove).not.toHaveBeenCalled();
    await pressWithin('Delete image', question()!);
    expect(remove).toHaveBeenCalledWith('asset-0');
    expect(wrapper.text()).toContain('No images yet');
  });

  it('leads with the picture just uploaded', async () => {
    const assets = many(25, (i) => asset(i));
    const { wrapper, desk } = await media(workspace({ assets }));
    const added = asset(99, { fileName: 'new.png' });
    desk.upload.mockImplementation(async () => {
      desk.workspace.value = workspace({ assets: [...assets, added] });
      return ResultExtensions.ok(added);
    });
    await chooseFile(wrapper, new File(['x'], 'new.png', { type: 'image/png' }));
    await wrapper.get('input[aria-label="Image source"]').setValue('Studio');
    await press(wrapper, 'Add to library');
    expect(wrapper.find('article img').attributes('alt')).toBe('new.png');
  });

  it('shows the chosen file as a picture before the upload', async () => {
    const create = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:chosen');
    const revoke = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);
    const { wrapper } = await media();
    await chooseFile(wrapper, new File(['x'], 'new.png', { type: 'image/png' }));
    expect(create).toHaveBeenCalledTimes(1);
    expect(wrapper.find('img[src="blob:chosen"]').exists()).toBe(true);
    closePages();
    expect(revoke).toHaveBeenCalledWith('blob:chosen');
  });

  it('loads the small picture, and the original when the API made none', async () => {
    const { wrapper } = await media();
    const picture = wrapper.get('article img');
    expect(picture.attributes('src')).toBe('/api/marketing/assets/asset-0/preview');
    expect(wrapper.get('article a').attributes('href')).toBe('/api/marketing/assets/asset-0');

    await picture.trigger('error');
    expect(picture.attributes('src')).toBe('/api/marketing/assets/asset-0');
  });

  it('loads every stored picture lazily and names its type in English', async () => {
    const { wrapper } = await media();
    expect(wrapper.findAll('article img').map((item) => item.attributes('loading'))).toEqual(['lazy']);
    expect(wrapper.get('article').text()).toContain('Product front view');
  });
});

describe('products', () => {
  it('shows a long catalogue a page at a time and starts over on a search', async () => {
    const { wrapper } = await open(workspace({ products: many(45, (i) => product(i)) }));
    expect(wrapper.findAll('article')).toHaveLength(20);
    await press(wrapper, 'Show more');
    expect(wrapper.findAll('article').length).toBeGreaterThanOrEqual(40);

    await wrapper.get('input[aria-label="Find a product"]').setValue('Nimcha 4');
    await flushPromises();
    expect(wrapper.findAll('article')).toHaveLength(6);
  });

  it('says an empty catalogue apart from a search that matches nothing', async () => {
    const empty = await open(workspace({ products: [] }));
    expect(empty.wrapper.text()).toContain('No products yet');
    closePages();

    const { wrapper } = await open();
    await wrapper.get('input[aria-label="Find a product"]').setValue('nothing like this');
    await flushPromises();
    expect(wrapper.text()).toContain('No matching product found');
  });

  it('draws no broken picture for a product without its image', async () => {
    const { wrapper } = await open(workspace({ products: [product(0, { heroAssetId: 'gone' })] }));
    expect(wrapper.find('article img').exists()).toBe(false);
    expect(wrapper.get('article').text()).toContain('No image');
  });

  it('loads product pictures lazily', async () => {
    const { wrapper } = await open();
    expect(wrapper.get('article img').attributes('loading')).toBe('lazy');
  });

  it('keeps a generation prompt across tabs and asks before a product card leaves with it', async () => {
    const { wrapper, router, desk } = await open();
    desk.navigate.mockImplementation((path: string) => void router.push(path));
    await press(wrapper, 'AI image');
    await wrapper.get('textarea[aria-label="Image prompt"]').setValue('A quiet studio background');
    await press(wrapper, 'Products');

    await press(wrapper, 'Create post');

    expect(router.currentRoute.value.path).toBe('/products');
    expect(question()).not.toBeNull();
    const field = wrapper.get('textarea[aria-label="Image prompt"]').element as HTMLTextAreaElement;
    expect(field.value).toBe('A quiet studio background');
  });
});

describe('what a person typed or chose here', () => {
  const file = new File(['x'], 'front.png', { type: 'image/png' });

  it.each<readonly [string, string, (wrapper: VueWrapper) => Promise<void>]>([
    ['a source text to review', 'Review text', (wrapper) => wrapper.get(ScanText).setValue('Is this safe to publish?')],
    ['a chosen file', 'Images', (wrapper) => chooseFile(wrapper, file)],
    ['the source of an image', 'Images', (wrapper) => wrapper.get(SourceNote).setValue('Shoot of 1 October')],
  ])('is not lost without a question: %s', async (_, tab, fill) => {
    const { wrapper, router } = await open();
    await press(wrapper, tab);
    await fill(wrapper);
    void router.push('/connections');
    await settle();
    expect(router.currentRoute.value.path).toBe('/products');
    expect(question()).not.toBeNull();
    await answer('Leave without saving');
    await settle();
    expect(router.currentRoute.value.path).toBe('/connections');
  });

  it('asks nothing when nothing was typed', async () => {
    const { wrapper, router } = await open();
    await press(wrapper, 'Review text');
    expect(wrapper.find(ScanText).exists()).toBe(true);
    await router.push('/connections');
    expect(router.currentRoute.value.path).toBe('/connections');
  });
});
