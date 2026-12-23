import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, ref } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

/** What the session route answers for one signed-in person. */
const person = (sub: string) => ({
  isAuthenticated: true,
  person: { sub, name: null, picture: null, email: null, phoneNumber: null },
  organization: { id: 'org-1' },
  permissions: ['marketing:edit'],
  csrfToken: 'token',
});
const signedOut = { isAuthenticated: false };

/** A page holding typed text, as an editor does. */
const Editor = defineComponent({
  setup() {
    const draft = ref('');
    return () =>
      h('input', {
        'aria-label': 'Draft',
        value: draft.value,
        onInput: (event: Event) => (draft.value = (event.target as HTMLInputElement).value),
      });
  },
});

let answer: unknown;
let wrapper: VueWrapper | undefined;
beforeEach(() => {
  vi.resetModules();
  answer = person('anna');
  vi.stubGlobal(
    'fetch',
    vi.fn(async () => Response.json({ data: answer })),
  );
});
afterEach(() => {
  wrapper?.unmount();
  wrapper = undefined;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

/** Mounts the outlet over one editor route with Anna signed in; `becomes` changes who the next read finds. */
async function open() {
  const session = await import('../src/session');
  const { default: PlaceOutlet } = await import('../src/PlaceOutlet.vue');
  await session.refreshIntegration();
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/posts/:id', component: Editor }],
  });
  await router.push('/posts/one');
  wrapper = mount(PlaceOutlet, { global: { plugins: [router] }, attachTo: document.body });
  await flushPromises();
  const becomes = async (next: unknown) => {
    answer = next;
    await session.refreshIntegration();
    await flushPromises();
  };
  return { router, becomes };
}

const field = () => wrapper!.find<HTMLInputElement>('input[aria-label="Draft"]');
const fence = () => wrapper!.find('fieldset');

describe('the open place when the session changes', () => {
  it('keeps the text through an expiry and the same person signing in again', async () => {
    const { becomes } = await open();
    await field().setValue('Anna’s unfinished title');
    const typedInto = field().element;

    await becomes(signedOut);
    expect(field().element).toBe(typedInto);
    expect(fence().attributes('disabled')).toBeDefined();

    await becomes(person('anna'));
    expect(field().element.value).toBe('Anna’s unfinished title');
    expect(fence().attributes('disabled')).toBeUndefined();
  });

  it('unmounts the place once another person signs in, and keeps it away', async () => {
    const { becomes } = await open();
    await field().setValue('Anna’s unfinished title');

    await becomes(signedOut);
    await becomes(person('boris'));
    expect(field().exists()).toBe(false);
    expect(document.body.textContent).not.toContain('Anna');

    await becomes(person('anna'));
    expect(field().exists()).toBe(false);
  });
});

describe('what the frame still said when the session changes', () => {
  it('drops the earlier person’s notice and toasts once another person signs in', async () => {
    const { becomes } = await open();
    const { default: NoticeBanner } = await import('../src/NoticeBanner.vue');
    const { feedbackBus } = await import('../src/Feedback');
    const reset = vi.spyOn(feedbackBus, 'reset');
    const banner = mount(NoticeBanner, { props: { message: 'Topic “Anna’s” saved.' } });

    await becomes(signedOut);
    expect(banner.text()).toContain('Anna’s');
    expect(reset).not.toHaveBeenCalled();

    await becomes(person('boris'));
    expect(banner.text()).toBe('');
    expect(reset).toHaveBeenCalledOnce();
    banner.unmount();
  });
});

describe('the open place when the address changes', () => {
  it('stays mounted through a move that changes only the hash', async () => {
    const { router } = await open();
    await field().setValue('Typed');
    const typedInto = field().element;

    for (const target of ['/posts/one#app-shell-main', '/posts/one']) {
      await router.push(target);
      await flushPromises();
      expect(field().element, target).toBe(typedInto);
      expect(field().element.value, target).toBe('Typed');
    }
  });

  it.each(['/posts/two', '/posts/one?tab=copy'])('mounts afresh for %s', async (target) => {
    const { router } = await open();
    await field().setValue('Typed');

    await router.push(target);
    await flushPromises();

    expect(field().element.value).toBe('');
  });
});
