import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { h, ref } from 'vue';

import ConfirmModal from '../src/ConfirmModal.vue';
import SaveConflictAlert from '../src/SaveConflictAlert.vue';

let wrapper: VueWrapper | undefined;

afterEach(() => {
  wrapper?.unmount();
  wrapper = undefined;
  document.body.innerHTML = '';
});

describe('the choice after someone else saved the same record', () => {
  const title = 'Someone else saved this post';
  const open = (props: Record<string, unknown> = {}) => {
    const alert = mount(SaveConflictAlert, { props: { title, ...props }, attachTo: document.body });
    wrapper = alert;
    return alert;
  };
  const button = (label: string) => wrapper!.findAll('button').find((item) => item.text().startsWith(label))!;

  it('says what the other version changed and what both did', () => {
    const alert = open({ changed: ['audience', 'purpose'], overlaps: ['purpose'] });
    expect(alert.text()).toContain('Changed there: audience, purpose.');
    expect(alert.text()).toContain('You both changed: purpose.');
  });

  it('says that two changes fit together, and nothing it does not know', () => {
    expect(open({ overlaps: [] }).text()).toContain('Keep mine keeps both.');
    wrapper!.unmount();
    expect(open().text()).not.toMatch(/Changed there|You /);
  });

  it('says that nothing is saved yet while their new item may be a rewrite of mine', () => {
    const text = open({ overlaps: ['Links'], doubles: ['Link “TikTok”'] }).text();
    expect(text).toContain('You both changed: Links.');
    expect(text).toContain('Theirs may be a rewrite of what you changed: Link “TikTok”.');
    expect(text).toContain('Keep mine shows both on the page and saves nothing yet.');
    expect(text).not.toContain('Keep mine saves them');
    wrapper!.unmount();
    expect(open({ overlaps: [], doubles: ['Link “TikTok”'] }).text()).not.toContain('Keep mine keeps both');
  });

  it('gives the focus to the next control when its buttons go with the choice', async () => {
    const isAsked = ref(true);
    const page = mount(
      () => [
        h('button', { id: 'before' }, 'Back'),
        isAsked.value ? h(SaveConflictAlert, { title }) : null,
        h('input', { id: 'after' }),
      ],
      { attachTo: document.body },
    );
    wrapper = page;
    button('Take theirs').element.focus();
    isAsked.value = false;
    await flushPromises();
    expect(document.activeElement?.id).toBe('after');

    // A choice that closes while the person is elsewhere leaves the focus there.
    isAsked.value = true;
    await flushPromises();
    page.get<HTMLElement>('#before').element.focus();
    isAsked.value = false;
    await flushPromises();
    expect(document.activeElement?.id).toBe('before');
  });

  it('sends the choice', async () => {
    const alert = open();
    await button('Keep mine').trigger('click');
    await button('Take theirs').trigger('click');
    expect(Object.keys(alert.emitted())).toEqual(expect.arrayContaining(['keep', 'take']));
  });

  it('offers only theirs, with the reason, when mine cannot be saved', async () => {
    const alert = open({ keepRefusal: 'Only people with approval access can save it.' });
    expect(button('Keep mine').attributes('aria-disabled')).toBe('true');
    expect(alert.text()).toContain('Only people with approval access can save it.');
    await button('Keep mine').trigger('click');
    expect(alert.emitted('keep')).toBeUndefined();
  });
});

describe('the question before an act', () => {
  const request = { title: 'Delete this post?', description: 'It is gone for good.', action: 'Delete post' };
  const dialog = () => document.querySelector('[role="alertdialog"]');

  async function ask() {
    const modal = mount(ConfirmModal, { attachTo: document.body });
    wrapper = modal;
    const answered = modal.vm.confirm(request);
    await flushPromises();
    return answered;
  }
  async function press(label: string) {
    [...dialog()!.querySelectorAll('button')].find((item) => item.textContent?.trim() === label)!.click();
    await flushPromises();
  }

  it.each([
    ['Delete post', true],
    ['Go back', false],
  ])('answers %s', async (label, answer) => {
    const asking = ask();
    await flushPromises();
    expect(dialog()?.textContent).toContain('It is gone for good.');
    await press(label);
    expect(await asking).toBe(answer);
  });

  it('answers no when it is closed without a choice', async () => {
    const asking = ask();
    await flushPromises();
    dialog()!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await flushPromises();
    expect(await asking).toBe(false);
  });

  it('gives the focus back near the button that asked, though the act removed it', async () => {
    const rows = ref(['one', 'two', 'three']);
    const question = ref<InstanceType<typeof ConfirmModal>>();
    wrapper = mount(
      () => [
        rows.value.map((id) => h('button', { id, key: id }, id)),
        h('a', { id: 'end', href: '#' }),
        h(ConfirmModal, { ref: question }),
      ],
      { attachTo: document.body },
    );
    const remove = async (id: string) => {
      document.querySelector<HTMLElement>(`#${id}`)!.focus();
      const asking = question.value!.confirm(request);
      await flushPromises();
      await press('Delete post');
      if (await asking) rows.value = rows.value.filter((row) => row !== id);
      await flushPromises();
      await vi.waitFor(() => expect(dialog()).toBeNull());
      return document.activeElement?.id;
    };
    expect(await remove('two')).toBe('three');
    expect(await remove('three')).toBe('end');
  });

  it('gives the focus back to the button of the menu whose row asked', async () => {
    const isOpen = ref(true);
    const question = ref<InstanceType<typeof ConfirmModal>>();
    wrapper = mount(
      () => [
        h('button', { id: 'menu', 'aria-haspopup': 'menu', 'aria-expanded': String(isOpen.value) }, 'More'),
        isOpen.value ? h('div', { role: 'menu' }, h('button', { id: 'row', role: 'menuitem' }, 'Delete')) : null,
        h('a', { id: 'end', href: '#' }),
        h(ConfirmModal, { ref: question }),
      ],
      { attachTo: document.body },
    );
    document.querySelector<HTMLElement>('#row')!.focus();
    const asking = question.value!.confirm(request);
    isOpen.value = false;
    await flushPromises();
    await press('Go back');
    expect(await asking).toBe(false);
    await vi.waitFor(() => expect(document.activeElement?.id).toBe('menu'));
  });
});
