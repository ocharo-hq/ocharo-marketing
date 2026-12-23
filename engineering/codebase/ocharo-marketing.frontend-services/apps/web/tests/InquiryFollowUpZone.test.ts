/// <reference types="node" />
import { afterEach, expect, it } from 'vitest';

import { closeInquiries, dueDate, inquiry, nextStep, openInquiries, owner, saveCard } from './helpers/InquiryDesk';
import { text, type } from './helpers/PlanningDesk';

// The operator's browser stands outside Tashkent.
process.env.TZ = 'Europe/London';

afterEach(closeInquiries);

it('reads and shows a follow-up in Tashkent time from any time zone', async () => {
  expect(new Date('2026-07-01T00:00:00Z').getTimezoneOffset()).toBe(-60);
  const { calls } = await openInquiries([
    inquiry(1),
    inquiry(2, { followUpAt: '2026-10-07T05:00:00Z', assignedTo: 'Atelier', nextStep: 'Reply' }),
  ]);
  expect(dueDate(2).value).toBe('2026-10-07T10:00');
  expect(text()).toContain('Follow-up due · 7 Oct 2026, 10:00');
  await type(owner(1), 'Atelier');
  await type(nextStep(1), 'Reply');
  await type(dueDate(1), '2026-10-08T10:00');
  await saveCard(1);
  expect(calls.find(({ method }) => method === 'PUT')!.body.followUp).toMatchObject({
    followUpAt: '2026-10-08T05:00:00.000Z',
  });
});
