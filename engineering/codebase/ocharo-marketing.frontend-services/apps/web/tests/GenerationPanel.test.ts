import { flushPromises, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { feedbackBus } from '@ocharomarketing/connect/Feedback';

import {
  answer,
  closePages,
  hasButton,
  job,
  openPage,
  press,
  productsDesk,
  question,
  workspace,
} from './helpers/ProductsDesk';

beforeEach(() => {
  vi.spyOn(feedbackBus, 'notify');
});
afterEach(closePages);

const Prompt = 'textarea[aria-label="Image prompt"]';
const prompt = (wrapper: VueWrapper) => (wrapper.get(Prompt).element as HTMLTextAreaElement).value;

async function open(jobs = [job(0)]) {
  const desk = productsDesk(workspace({ generationJobs: jobs }));
  const page = await openPage('/connections', desk);
  await press(page.wrapper, 'Prepare photo');
  return { ...page, desk };
}

describe('generation prompt', () => {
  it('survives a view switch and holds the page until the operator answers', async () => {
    const { wrapper, router } = await open();
    await wrapper.get(Prompt).setValue('A quiet studio background');
    await press(wrapper, 'Channels');
    await press(wrapper, 'Prepare photo');
    expect(prompt(wrapper)).toBe('A quiet studio background');

    void router.push('/posts/new');
    await flushPromises();
    expect(router.currentRoute.value.path).toBe('/connections');
    await answer('Continue editing');
    expect(prompt(wrapper)).toBe('A quiet studio background');
  });

  it('lets the page go once the prompt was sent', async () => {
    const { wrapper, router, desk } = await open();
    await wrapper.get(Prompt).setValue('A quiet studio background');
    await press(wrapper, 'Generate image');
    expect(desk.generate).toHaveBeenCalledTimes(1);
    await router.push('/posts/new');
    expect(router.currentRoute.value.path).toBe('/posts/new');
  });
});

describe('generation history', () => {
  const failed = job(1, { status: 'failed', message: 'The provider was disabled before this job started.' });
  const unknown = job(2, { status: 'unknown', message: 'External execution did not finish reliably.' });

  it('shows the reason as the API sends it', async () => {
    const { wrapper } = await open([failed, unknown]);
    expect(wrapper.text()).toContain('The provider was disabled before this job started.');
    expect(wrapper.text()).toContain('External execution did not finish reliably.');
    expect(wrapper.text()).not.toContain('Needs attention');
  });

  it('offers Retry for a job that made nothing, never for an unknown outcome', async () => {
    const { wrapper } = await open([failed, unknown, job(3)]);
    const articles = wrapper.findAll('article');
    const retries = articles.map((item) => item.findAll('button').some((button) => button.text() === 'Retry'));
    expect(retries).toEqual([true, false, false]);
  });

  it('puts the failed request back in the form, asking before it replaces typed text', async () => {
    const { wrapper, desk } = await open([failed]);
    await wrapper.get(Prompt).setValue('Half written');

    await press(wrapper, 'Retry');
    expect(question()).not.toBeNull();
    await answer('Continue editing');
    expect(prompt(wrapper)).toBe('Half written');

    await press(wrapper, 'Retry');
    await answer('Leave without saving');
    expect(prompt(wrapper)).toBe('Prompt of job 1');
    expect(desk.generate).not.toHaveBeenCalled();

    await press(wrapper, 'Generate image');
    expect(desk.generate).toHaveBeenCalledWith(
      expect.objectContaining({ prompt: 'Prompt of job 1', provider: 'gemini', productId: 'product-0' }),
    );
  });

  it('sends a failed request again with its source images and its model', async () => {
    const { wrapper, desk } = await open([
      job(1, { status: 'failed', referenceAssetIds: ['asset-0'], model: 'image-2' }),
    ]);
    await press(wrapper, 'Retry');
    await press(wrapper, 'Generate image');
    expect(desk.generate).toHaveBeenCalledWith(
      expect.objectContaining({ referenceAssetIds: ['asset-0'], model: 'image-2' }),
    );
  });

  it('shows a long history a page at a time', async () => {
    const { wrapper } = await open(Array.from({ length: 25 }, (_, index) => job(index)));
    expect(wrapper.findAll('article')).toHaveLength(20);
    await press(wrapper, 'Show more');
    expect(wrapper.findAll('article')).toHaveLength(25);
    expect(hasButton(wrapper, 'Show more')).toBe(false);
  });

  it('loads output pictures lazily', async () => {
    const { wrapper } = await open([job(0, { outputAssetIds: ['asset-0'] })]);
    const picture = wrapper.get('article img');
    expect(picture.attributes('loading')).toBe('lazy');
    expect(picture.attributes('alt')).toBe('Generated image');
  });
});

describe('connections', () => {
  it('claims no local workspace on a deployed host', async () => {
    const { wrapper } = await openPage('/connections', productsDesk());
    expect(wrapper.text()).not.toContain('local workspace');
    expect(wrapper.text()).toContain('download a ZIP package');
  });
});
