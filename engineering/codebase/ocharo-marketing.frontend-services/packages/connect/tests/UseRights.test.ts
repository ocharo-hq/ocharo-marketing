import { mount } from '@vue/test-utils';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { nextTick } from 'vue';

import RightsButton from '../src/RightsButton.vue';
import { integrationSession } from '../src/session';
import { useRights } from '../src/UseRights';

afterEach(() => {
  integrationSession.value = null;
});

describe('what the signed-in person may not do', () => {
  const Editing = 'Only people with editing access can do this.';
  const Publishing = 'Only people with approval access can publish.';

  it.each([
    ['a viewer', { active: true, canEdit: false, canApprove: false }, Editing, Publishing],
    ['an editor', { active: true, canEdit: true, canApprove: false }, null, Publishing],
    ['an approver', { active: true, canEdit: true, canApprove: true }, null, null],
    // The session's own notice speaks then; a reason about rights would be false.
    ['a person whose sign-in expired', { active: false, canEdit: false, canApprove: false }, null, null],
    ['nobody yet', null, null, null],
  ])('%s', (_person, session, editing, publishing) => {
    integrationSession.value = session;
    const rights = useRights(Publishing);
    expect([rights.editRefusal.value, rights.approvalRefusal.value]).toEqual([editing, publishing]);
  });

  it('is told by the button of an act, before anything the page still lacks', async () => {
    const run = vi.fn();
    const attrs = { needs: 'edit', isDisabled: true, onClick: run } as const;
    const wrapper = mount(RightsButton, { props: attrs, slots: { default: () => 'Save' }, attachTo: document.body });
    expect(wrapper.get('button').attributes('disabled')).toBeDefined();
    integrationSession.value = { active: true, canEdit: false, canApprove: false };
    await nextTick();
    const button = wrapper.get('button');
    expect(button.attributes('disabled')).toBeUndefined();
    expect(button.attributes('aria-disabled')).toBe('true');
    expect(button.text()).toBe(`Save${Editing}`);
    await button.trigger('click');
    expect(run).not.toHaveBeenCalled();
    wrapper.unmount();
  });
});
