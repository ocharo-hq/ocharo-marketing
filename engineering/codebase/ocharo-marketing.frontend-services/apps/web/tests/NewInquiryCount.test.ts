import { defineComponent, h, ref } from 'vue';
import { afterEach, expect, it } from 'vitest';

import { useNewInquiryCount } from '../src/application/inquiries';
import InquiriesPage from '../src/presentation/inquiries/InquiriesPage.vue';
import { closeInquiries, inquiry, note, openInquiries, returnToTab, saveCard } from './helpers/InquiryDesk';
import { problem, settle, type } from './helpers/PlanningDesk';

afterEach(closeInquiries);

it('counts unanswered enquiries, again after a save and when the tab comes back', async () => {
  const isAllowed = ref(false);
  const Host = defineComponent({
    setup() {
      const count = useNewInquiryCount(() => isAllowed.value);
      return () => [h('output', String(count.value)), h(InquiriesPage)];
    },
  });
  const { store, calls, state } = await openInquiries([inquiry(1), inquiry(2), inquiry(3, { status: 'closed' })], {
    component: Host,
  });
  const count = () => document.querySelector('output')!.textContent;
  const reads = () => calls.filter(({ body }) => body.limit === 1);
  expect(count()).toBe('null');
  expect(reads()).toHaveLength(0);
  isAllowed.value = true;
  await settle();
  expect(count()).toBe('2');
  expect(reads()).toHaveLength(1);

  store.change(inquiry(2).id, { status: 'contacted' });
  await type(note(1), 'Called');
  await saveCard(1);
  expect(count()).toBe('1');

  store.add(inquiry(9));
  await returnToTab();
  expect(count()).toBe('2');

  state.intercept = () => problem(503);
  await returnToTab();
  expect(count()).toBe('2');

  isAllowed.value = false;
  await settle();
  expect(count()).toBe('null');
});
