import { afterEach, describe, expect, it, vi } from 'vitest';

import {
  applyFilters,
  card,
  closeInquiries,
  findCard,
  inquiry,
  note,
  openInquiries,
  returnToTab,
  saveCard,
} from './helpers/InquiryDesk';
import { press, problem, settle, text, type } from './helpers/PlanningDesk';

afterEach(closeInquiries);

const many = (count: number) => Array.from({ length: count }, (_, index) => inquiry(index + 1));
const names = () => [...document.querySelectorAll('article h2')].map((item) => item.textContent?.trim());
const pick = async (wrapper: Awaited<ReturnType<typeof openInquiries>>['wrapper'], label: string, value: string) => {
  wrapper
    .findAllComponents({ name: 'MarketingSelect' })
    .find((picker) => picker.props('label') === label)!
    .vm.$emit('update:modelValue', value);
  await settle();
};

describe('the enquiry list', () => {
  it('keeps the unsaved edits of an enquiry the reloaded list no longer holds', async () => {
    const { state, desk } = await openInquiries([inquiry(1), inquiry(2)]);
    await type(note(1), 'Called back');
    await type(note(2), 'Not saved yet');
    state.intercept = ({ path }) =>
      path === '/inquiries/search'
        ? {
            total: 1,
            offset: 0,
            limit: 20,
            observedAt: '2026-10-07T06:01:00Z',
            items: [inquiry(1, { revision: 2, note: 'Called back' })],
          }
        : undefined;
    await saveCard(1);
    expect(note(2).value).toBe('Not saved yet');
    expect(note(1).value).toBe('Called back');
    expect(desk.notice.value ?? text()).toContain('Follow-up saved');
  });

  it('narrows in the API and keeps unsaved edits beside the new list', async () => {
    const { wrapper, calls } = await openInquiries([inquiry(1), inquiry(2, { status: 'contacted' })]);
    await type(note(1), 'Half written');
    await pick(wrapper, 'Enquiry status', 'contacted');
    await pick(wrapper, 'Follow-up filter', 'unassigned');
    await type(document.querySelector('input[type="search"]'), ' visitor ');
    await applyFilters();
    expect(calls.at(-1)).toMatchObject({
      method: 'POST',
      path: '/inquiries/search',
      body: { status: 'contacted', followUp: 'unassigned', search: 'visitor', offset: 0, limit: 20 },
    });
    expect(text()).toContain('1 matching enquiries');
    expect(text()).toContain('Unsaved, outside this list');
    expect(note(1).value).toBe('Half written');
    expect(findCard(2)).toBeDefined();
  });

  it('leaves no trace of a search in an address, in storage or in a log', async () => {
    const logs = (['log', 'info', 'warn', 'error', 'debug'] as const).map((level) => vi.spyOn(console, level));
    const { router, calls } = await openInquiries([inquiry(1)]);
    await type(document.querySelector('input[type="search"]'), '+998 00 000 00 00');
    await applyFilters();
    expect(calls.at(-1)!.body.search).toBe('+998 00 000 00 00');
    const addresses = vi
      .mocked(fetch)
      .mock.calls.map(([input]) => String(input instanceof Request ? input.url : input));
    expect(addresses.join(' ')).not.toMatch(/998|search=/);
    expect(router.currentRoute.value.fullPath).toBe('/inquiries');
    expect(JSON.stringify({ ...localStorage, ...sessionStorage })).not.toContain('998');
    expect(JSON.stringify(logs.map((log) => log.mock.calls))).not.toContain('998');
    logs.forEach((log) => log.mockRestore());
  });

  it('shows more on request, without skipping an enquiry when others left the list meanwhile', async () => {
    const { wrapper, store } = await openInquiries(many(45));
    await pick(wrapper, 'Enquiry status', 'new');
    await applyFilters();
    expect(names()).toHaveLength(20);
    for (const id of [1, 2, 3]) store.change(inquiry(id).id, { status: 'contacted' });
    await press('Show more');
    expect(findCard(21)).toBeDefined();
    expect(findCard(22)).toBeDefined();
    expect(findCard(23)).toBeDefined();
    expect(text()).toContain('42 matching enquiries');
  });

  it('brings in new enquiries and drops answered ones when the tab comes back', async () => {
    const { wrapper, store } = await openInquiries([inquiry(5), inquiry(6), inquiry(7)]);
    await pick(wrapper, 'Enquiry status', 'new');
    await applyFilters();
    await type(note(7), 'Mine, unsaved');
    store.add(inquiry(1));
    store.change(inquiry(6).id, { status: 'contacted' });
    store.change(inquiry(7).id, { status: 'contacted', note: 'Already answered' });
    await returnToTab();
    expect(names()).toEqual(['Visitor 1', 'Visitor 5', 'Visitor 7']);
    expect(text()).toContain('2 matching enquiries');
    expect(note(7).value).toBe('Mine, unsaved');
    expect(card(7).textContent).toContain('Someone else saved this enquiry first');
    expect(card(7).textContent).toContain('Already answered');
  });

  it('drops an enquiry its own save took out of the filter, however many match', async () => {
    const { wrapper, store } = await openInquiries(many(130));
    await pick(wrapper, 'Enquiry status', 'new');
    await applyFilters();
    expect(names()).toContain('Visitor 1');
    await pick(wrapper, 'Status', 'contacted');
    await saveCard(1);
    expect(store.records.get(inquiry(1).id)!.status).toBe('contacted');
    expect(names()).not.toContain('Visitor 1');
    expect(text()).toContain('129 matching enquiries');
  });

  it('says a failed read failed, never empty, and reads again', async () => {
    let isUp = false;
    const { desk } = await openInquiries([inquiry(1)], {
      intercept: () => (isUp ? undefined : problem(503)),
    });
    expect(text()).toContain('Enquiries are unavailable right now.');
    expect(text()).not.toContain('No enquiries in this view.');
    expect(text()).not.toContain('matching enquiries');
    expect(desk.error.value).toContain('try again');
    isUp = true;
    await press('Retry');
    expect(findCard(1)).toBeDefined();
  });

  it('keeps the list when a refresh fails, and says it may be old', async () => {
    const { state } = await openInquiries([inquiry(1)]);
    state.intercept = () => problem(503);
    await press('Refresh');
    expect(findCard(1)).toBeDefined();
    expect(text()).toContain('it may be out of date');
    expect(text()).not.toContain('unavailable right now');
  });

  it('confirms an empty list', async () => {
    await openInquiries([]);
    expect(text()).toContain('0 matching enquiries');
    expect(text()).toContain('No enquiries in this view.');
  });

  it('says when the catalogue could not confirm the piece, and links it', async () => {
    await openInquiries([inquiry(1, { isProductUnverified: true, productId: 'product' }), inquiry(2)]);
    expect(card(1).textContent).toContain('the piece is not confirmed');
    expect(card(1).textContent).toContain('Nimcha');
    expect(card(2).textContent).not.toContain('not confirmed');
    const link = card(1).querySelector('a')!;
    expect(link.textContent).toContain('Open the piece');
    expect(link.href).toBe('https://public.example.test/catalogue/pieces/sample/');
  });

  it('never links an enquiry to another site', async () => {
    await openInquiries([inquiry(1, { sourcePath: '//elsewhere.example.test/catalogue/' })]);
    expect(card(1).querySelector('a')).toBeNull();
  });

  it('asks before leaving while an enquiry has unsaved edits', async () => {
    const { router } = await openInquiries([inquiry(1)]);
    await type(note(1), 'Half written');
    void router.push('/elsewhere');
    await vi.waitFor(() => expect(document.querySelector('[role="alertdialog"]')).not.toBeNull());
    expect(router.currentRoute.value.path).toBe('/inquiries');
  });
});
