import { flushPromises, mount } from '@vue/test-utils';
import { afterEach, expect, it, vi } from 'vitest';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';

import CardPreview from '../src/presentation/common/CardPreview.vue';

const { previewCard } = vi.hoisted(() => ({ previewCard: vi.fn() }));
vi.mock('../src/application/common', () => ({ useMarketingWorkspace: () => ({ previewCard }) }));
vi.mock('@wod-sdk-beta/fe/foundation/observers', () => ({ useResizeObserver: vi.fn() }));

afterEach(() => {
  vi.useRealTimers();
});

it('asks for a product only while none is chosen', async () => {
  vi.useFakeTimers();
  previewCard.mockResolvedValue(ResultExtensions.ok({ html: '', issues: ['The product has no front image.'] }));
  const composition = { productId: 'piece-1', presetId: 'editorial', title: 'A piece', locale: 'en' } as const;
  const wrapper = mount(CardPreview, { props: { composition } });
  await vi.advanceTimersByTimeAsync(200);
  await flushPromises();

  expect(wrapper.text()).toContain('No preview yet');
  expect(wrapper.text()).not.toContain('Choose a product');

  await wrapper.setProps({ composition: { ...composition, productId: '' } });
  await vi.advanceTimersByTimeAsync(200);
  await flushPromises();
  expect(wrapper.text()).toContain('Choose a product');
  wrapper.unmount();
});
