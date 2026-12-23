import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, ref, useTemplateRef, type Component } from 'vue';
import { createMemoryHistory, createRouter, RouterView } from 'vue-router';

import UnsavedChangesGuard from '../src/UnsavedChangesGuard.vue';
import { unsavedWork } from '../src/UnsavedWork';

const isDirty = ref(false);
const isSecondDirty = ref(false);
let askInPage: () => Promise<boolean>;
let wrapper: VueWrapper | undefined;

/** An editor whose route record serves every story, as Editorial's does. */
const Editor = defineComponent({
  setup() {
    const guard = useTemplateRef<InstanceType<typeof UnsavedChangesGuard>>('guard');
    askInPage = () => guard.value!.confirmDiscard();
    return () => h(UnsavedChangesGuard, { ref: 'guard', isDirty: isDirty.value });
  },
});

/** A page holding two editors, each with its own guard. */
const TwoEditors = {
  render: () => [
    h(UnsavedChangesGuard, { isDirty: isDirty.value }),
    h(UnsavedChangesGuard, { isDirty: isSecondDirty.value }),
  ],
};

async function open(editor: Component = Editor) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/stories/:id', component: editor },
      { path: '/topics', component: { render: () => h('p', 'Topics') } },
    ],
  });
  await router.push('/stories/one');
  wrapper = mount(RouterView, { global: { plugins: [router] }, attachTo: document.body });
  await flushPromises();
  return router;
}

const question = () => document.querySelector<HTMLElement>('[role="alertdialog"]');
async function answer(label: string) {
  [...question()!.querySelectorAll('button')].find((button) => button.textContent?.trim() === label)!.click();
  await flushPromises();
}
function unloadPrevented() {
  const event = new Event('beforeunload', { cancelable: true });
  window.dispatchEvent(event);
  return event.defaultPrevented;
}

/** Answers "Leave without saving" to every question the page puts up, one after another. */
async function leaveWhileAsked() {
  for (let asked = 0; asked < 2 && question(); asked++) {
    await answer('Leave without saving');
    await vi.waitFor(() => expect(document.querySelectorAll('[role="alertdialog"]').length).toBeLessThan(2));
  }
}

afterEach(() => {
  isDirty.value = false;
  isSecondDirty.value = false;
  wrapper?.unmount();
  document.body.innerHTML = '';
});

describe('unsaved-changes guard', () => {
  it.each([
    ['another place', '/topics'],
    ['another record of the same route', '/stories/two'],
    ['another query of the same place', '/stories/one?tab=copy'],
  ])('holds a navigation to %s until the operator answers', async (_case, target) => {
    const router = await open();
    isDirty.value = true;
    await flushPromises();

    await router.push(target);
    await flushPromises();
    expect(router.currentRoute.value.fullPath).toBe('/stories/one');
    expect(question()?.textContent).toContain('Unsaved changes');

    await answer('Continue editing');
    await vi.waitFor(() => expect(question()).toBeNull());
    expect(router.currentRoute.value.fullPath).toBe('/stories/one');

    await router.push(target);
    await flushPromises();
    await answer('Leave without saving');
    expect(router.currentRoute.value.fullPath).toBe(target);
  });

  it('lets a clean editor go without a question', async () => {
    const router = await open();
    await router.push('/topics');
    expect(router.currentRoute.value.fullPath).toBe('/topics');
    expect(question()).toBeNull();
  });

  it('guards the page’s unload and holds sign-out only while there is something to lose', async () => {
    await open();
    expect(unloadPrevented()).toBe(false);
    expect(unsavedWork.value).toBe(false);

    isDirty.value = true;
    await flushPromises();
    expect(unloadPrevented()).toBe(true);
    expect(unsavedWork.value).toBe(true);

    wrapper!.unmount();
    wrapper = undefined;
    expect(unloadPrevented()).toBe(false);
    expect(unsavedWork.value).toBe(false);
  });

  it('asks before an in-page act drops the edits, and answers at once when nothing is unsaved', async () => {
    const router = await open();
    expect(await askInPage()).toBe(true);

    isDirty.value = true;
    await flushPromises();
    const kept = askInPage();
    await flushPromises();
    await answer('Continue editing');
    expect(await kept).toBe(false);

    const dropped = askInPage();
    await flushPromises();
    await answer('Leave without saving');
    expect(await dropped).toBe(true);
    expect(router.currentRoute.value.fullPath).toBe('/stories/one');
  });

  it('lets a move that changes only the hash pass without a question, both ways', async () => {
    const router = await open();
    isDirty.value = true;
    await flushPromises();

    await router.push('/stories/one#app-shell-main');
    await flushPromises();
    expect(question()).toBeNull();
    expect(router.currentRoute.value.fullPath).toBe('/stories/one#app-shell-main');

    await router.push('/stories/one');
    await flushPromises();
    expect(question()).toBeNull();
    expect(router.currentRoute.value.fullPath).toBe('/stories/one');
  });
});

describe('leaving by the browser’s own buttons', () => {
  /** Opens the editor after two other places, with unsaved edits. */
  async function openLast() {
    const router = await open();
    for (const path of ['/topics', '/stories/two', '/stories/one']) await router.push(path);
    isDirty.value = true;
    await flushPromises();
    return router;
  }

  it('goes on back after Back, Leave and Back again', async () => {
    const router = await openLast();
    router.back();
    await flushPromises();
    expect(router.currentRoute.value.fullPath).toBe('/stories/one');
    await answer('Leave without saving');
    expect(router.currentRoute.value.fullPath).toBe('/stories/two');

    isDirty.value = false;
    await flushPromises();
    router.back();
    await flushPromises();
    expect(router.currentRoute.value.fullPath).toBe('/topics');
    router.go(2);
    await flushPromises();
    expect(router.currentRoute.value.fullPath).toBe('/stories/one');
  });

  it('asks again for an address left before', async () => {
    const router = await openLast();
    for (const leave of [() => router.back(), () => void router.push('/stories/two')]) {
      leave();
      await flushPromises();
      expect(question()).not.toBeNull();
      await answer('Leave without saving');
      await vi.waitFor(() => expect(question()).toBeNull());
      expect(router.currentRoute.value.fullPath).toBe('/stories/two');
      isDirty.value = false;
      await flushPromises();
      await router.push('/stories/one');
      isDirty.value = true;
      await flushPromises();
    }
    await router.push('/stories/two');
    await flushPromises();
    expect(router.currentRoute.value.fullPath).toBe('/stories/one');
    expect(question()).not.toBeNull();
  });
});

describe('two guards on one page', () => {
  it('asks once for both, and one answer leaves', async () => {
    const router = await open(TwoEditors);
    isDirty.value = isSecondDirty.value = true;
    await flushPromises();

    await router.push('/topics');
    await flushPromises();
    expect(document.querySelectorAll('[role="alertdialog"]')).toHaveLength(1);
    await answer('Leave without saving');

    expect(router.currentRoute.value.fullPath).toBe('/topics');
  });

  it('still asks for the second after leaving, continuing and saving the first', async () => {
    const router = await open(TwoEditors);
    isDirty.value = isSecondDirty.value = true;
    await flushPromises();
    await router.push('/topics');
    await flushPromises();
    await leaveWhileAsked();
    if (question()) await answer('Continue editing');
    await vi.waitFor(() => expect(question()).toBeNull());
    if (router.currentRoute.value.path !== '/stories/one') await router.push('/stories/one');
    await flushPromises();

    isDirty.value = false;
    await flushPromises();
    await router.push('/topics');
    await flushPromises();

    expect(router.currentRoute.value.fullPath).toBe('/stories/one');
    expect(question()?.textContent).toContain('Unsaved changes');
  });

  it('keeps the unload held and sign-out held for the second after the first is saved', async () => {
    await open(TwoEditors);
    isDirty.value = isSecondDirty.value = true;
    await flushPromises();

    isDirty.value = false;
    await flushPromises();

    expect(unloadPrevented()).toBe(true);
    expect(unsavedWork.value).toBe(true);
    isSecondDirty.value = false;
    await flushPromises();
    expect(unloadPrevented()).toBe(false);
    expect(unsavedWork.value).toBe(false);
  });
});
