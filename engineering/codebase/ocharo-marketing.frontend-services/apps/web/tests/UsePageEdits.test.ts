import { flushPromises, mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';
import { defineComponent, h, ref, type ComputedRef } from 'vue';

import { providePageEdits, usePageEdits } from '../src/application/common';

const isTyped = ref(false);
const isShown = ref(true);
let ask: () => Promise<boolean>;

/** A panel holding typed text. */
const Panel = defineComponent({
  setup() {
    ask = usePageEdits(() => isTyped.value).confirmDiscard;
    return () => h('p', 'Panel');
  },
});

/** A page whose one guard reads what its panels hold; `answer` is what the operator says. */
function page(answer: boolean) {
  let hasEdits!: ComputedRef<boolean>;
  const host = {
    setup() {
      hasEdits = providePageEdits(() => Promise.resolve(answer));
      return () => (isShown.value ? h(Panel) : null);
    },
  };
  isTyped.value = false;
  isShown.value = true;
  const wrapper = mount(host);
  return { wrapper, hasEdits };
}

describe('a page’s unsaved panel text', () => {
  it('is dirty while a mounted panel holds typed text, and no longer once the panel is gone', async () => {
    const { wrapper, hasEdits } = page(true);
    expect(hasEdits.value).toBe(false);

    isTyped.value = true;
    expect(hasEdits.value).toBe(true);

    isShown.value = false;
    await flushPromises();
    expect(hasEdits.value).toBe(false);
    wrapper.unmount();
  });

  it.each([true, false])('gives a panel the page’s own answer: %s', async (answer) => {
    const { wrapper } = page(answer);
    expect(await ask()).toBe(answer);
    wrapper.unmount();
  });

  it('refuses to drop text where no page can ask', async () => {
    const wrapper = mount(Panel);
    expect(await ask()).toBe(false);
    wrapper.unmount();
  });
});
