import { afterEach, describe, expect, it } from 'vitest';

import {
  card,
  closeInquiries,
  dueDate,
  inquiry,
  nextStep,
  note,
  openInquiries,
  owner,
  saveCard,
} from './helpers/InquiryDesk';
import { findButton, press, problem, settle, text, type } from './helpers/PlanningDesk';

afterEach(closeInquiries);

const first = inquiry(1).id;
const conflictTitle = 'Someone else saved this enquiry first';

describe('a follow-up', () => {
  it('sends the follow-up and confirms it', async () => {
    const { calls, desk } = await openInquiries([inquiry(1)]);
    await type(owner(1), 'Atelier');
    await type(dueDate(1), '2026-10-08T15:30');
    await type(nextStep(1), 'Confirm the measurements');
    await saveCard(1);
    const sent = calls.find(({ method }) => method === 'PUT')!;
    expect(sent.path).toBe(`/inquiries/${first}`);
    expect(sent.body).toEqual({
      expectedRevision: 1,
      status: 'new',
      note: null,
      followUp: {
        assignedTo: 'Atelier',
        followUpAt: '2026-10-08T10:30:00.000Z',
        nextStep: 'Confirm the measurements',
      },
    });
    expect(desk.notice.value).toBe('Follow-up saved. No outgoing message or order was created.');
    expect(text()).not.toContain('Unsaved changes');
    expect(dueDate(1).value).toBe('2026-10-08T15:30');
  });

  it('sends the status key, not its label', async () => {
    const { wrapper, calls } = await openInquiries([inquiry(1)]);
    const picker = wrapper
      .findAllComponents({ name: 'MarketingSelect' })
      .find((control) => control.props('label') === 'Status')!;
    expect(picker.props('options')).toContainEqual({ value: 'contacted', label: 'Contacted' });
    picker.vm.$emit('update:modelValue', 'contacted');
    await settle();
    await saveCard(1);
    expect(calls.find(({ method }) => method === 'PUT')!.body.status).toBe('contacted');
  });

  it('sends nothing until something changed', async () => {
    const { calls } = await openInquiries([inquiry(1, { followUpAt: '2026-10-08T10:30:00+00:00' })]);
    await type(dueDate(1), '2026-10-08T15:30');
    expect(findButton('Save update')!.disabled).toBe(true);
    await saveCard(1);
    expect(calls.some(({ method }) => method === 'PUT')).toBe(false);
  });

  it('shows why the API refused and keeps what was typed', async () => {
    const { desk, state } = await openInquiries([inquiry(1)]);
    await type(note(1), 'My note');
    state.intercept = ({ method }) =>
      method === 'PUT' ? problem(400, 'A scheduled follow-up needs an owner and next step.') : undefined;
    await saveCard(1);
    expect(desk.error.value).toBe('A scheduled follow-up needs an owner and next step.');
    expect(note(1).value).toBe('My note');
    expect(card(1).textContent).toContain('Unsaved changes');
  });

  it('drops the edits of one enquiry only when asked', async () => {
    const { calls } = await openInquiries([inquiry(1, { note: 'Stored' }), inquiry(2)]);
    await type(note(1), 'Typed');
    await type(note(2), 'Another');
    await press('Discard changes', card(1));
    expect(note(1).value).toBe('Stored');
    expect(note(2).value).toBe('Another');
    expect(calls.some(({ method }) => method === 'PUT')).toBe(false);
  });
});

describe('an enquiry someone else saved first', () => {
  /** Types a note, then lets another operator answer the enquiry before it is saved. */
  async function collide(theirs: Record<string, unknown>) {
    const page = await openInquiries([inquiry(1)]);
    await type(note(1), 'My note');
    page.store.change(first, theirs);
    await saveCard(1);
    return page;
  }

  it('shows what they saved and keeps mine on their revision', async () => {
    const { calls } = await collide({ status: 'contacted', assignedTo: 'Another operator' });
    expect(text()).toContain(conflictTitle);
    expect(card(1).textContent).toContain('Another operator');
    expect(note(1).value).toBe('My note');
    expect(findButton('Save update')!.disabled).toBe(true);
    await press('Keep mine');
    expect(calls.filter(({ method }) => method === 'PUT').at(-1)!.body).toEqual({
      expectedRevision: 2,
      status: 'contacted',
      note: 'My note',
      followUp: { assignedTo: 'Another operator', followUpAt: null, nextStep: null },
    });
    expect(text()).not.toContain(conflictTitle);
    expect(text()).not.toContain('Unsaved changes');
  });

  it('takes theirs when the operator chooses it', async () => {
    const { calls } = await collide({ note: 'Their note' });
    await press('Take theirs');
    expect(note(1).value).toBe('Their note');
    expect(text()).not.toContain('Unsaved changes');
    expect(calls.filter(({ method }) => method === 'PUT')).toHaveLength(1);
  });

  it('is not a dead end when their version cannot be read', async () => {
    const page = await openInquiries([inquiry(1)]);
    await type(note(1), 'My note');
    page.store.change(first, { note: 'Their note' });
    page.state.intercept = ({ method }) => (method === 'GET' ? problem(503) : undefined);
    await saveCard(1);
    expect(page.desk.error.value).toBe('The enquiry changed. Reload it first.');
    expect(text()).not.toContain(conflictTitle);
    page.state.intercept = undefined;
    await saveCard(1);
    expect(text()).toContain(conflictTitle);
    expect(note(1).value).toBe('My note');
  });

  it('recognises its own save after a lost answer', async () => {
    const { store, state, desk } = await openInquiries([inquiry(1)]);
    await type(note(1), 'My note ');
    state.intercept = ({ method, body }) => {
      if (method !== 'PUT') return undefined;
      store.update(first, { ...body, note: 'My note' });
      throw new TypeError('Failed to fetch');
    };
    await saveCard(1);
    expect(note(1).value).toBe('My note ');
    expect(desk.error.value).toContain('try again');
    state.intercept = undefined;
    await saveCard(1);
    expect(text()).not.toContain(conflictTitle);
    expect(text()).not.toContain('Unsaved changes');
    expect(store.records.get(first)!.revision).toBe(2);
    expect(desk.notice.value).toContain('Follow-up saved');
  });
});

describe('recorded activity', () => {
  const entry = (revision: number) => ({
    revision,
    recordedAt: '2026-10-07T05:00:00Z',
    actor: 'operator-2',
    status: 'contacted',
    note: `Note ${revision}`,
  });

  it('shows the newest changes, then earlier ones', async () => {
    const { store, calls } = await openInquiries([inquiry(1, { revision: 26 })]);
    store.activity[first] = Array.from({ length: 25 }, (_, index) => entry(26 - index));
    await press('View activity');
    expect(text()).toContain('Recorded by operator-2 · Owner: Unassigned');
    expect(text()).toContain('Note 26');
    expect(text()).not.toContain('Note 2 ');
    await press('Earlier activity');
    expect(calls.at(-1)!.query.get('beforeRevision')).toBe('7');
    expect([...document.querySelectorAll('li')].at(-1)!.textContent).toContain('Note 2');
  });

  it('reads the history again after a save', async () => {
    await openInquiries([inquiry(1)]);
    await press('View activity');
    expect(text()).toContain('No recorded changes yet.');
    await type(note(1), 'Asked for the size');
    await saveCard(1);
    expect(text()).toContain('Revision 2 · New');
    expect(text()).not.toContain('No recorded changes yet.');
  });

  it('says a failed read failed, and reads again', async () => {
    const { state } = await openInquiries([inquiry(1)]);
    state.intercept = ({ path }) => (path.endsWith('/activity') ? problem(503) : undefined);
    await press('View activity');
    expect(text()).toContain('The activity is unavailable right now.');
    expect(text()).not.toContain('No recorded changes yet.');
    state.intercept = undefined;
    await press('Retry');
    expect(text()).toContain('No recorded changes yet.');
  });
});
