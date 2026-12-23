import { afterEach, describe, expect, it, vi } from 'vitest';
import { flushPromises, type VueWrapper } from '@vue/test-utils';

import { mountMarketing } from './helpers/MarketingApp';

let wrapper: VueWrapper | undefined;
/** The phone bar's button that opens every other section. */
const menu = () => wrapper!.get('[aria-label="Marketing sections"] button[aria-haspopup="dialog"]');
/** One link of the open menu. */
const link = (path: string) => document.querySelector<HTMLAnchorElement>(`[role="dialog"] a[href="${path}"]`)!;
const written = (element: Element) => element.textContent!.replace(/\s+/g, ' ').trim();

async function openPhone(newInquiries: number) {
  wrapper = (await mountMarketing('/channels', { width: 390, newInquiries })).wrapper;
}

afterEach(() => {
  wrapper?.unmount();
  wrapper = undefined;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

describe('new enquiries on a phone', () => {
  it('counts them on the closed menu button and beside Enquiries in the menu', async () => {
    await openPhone(3);

    expect(menu().attributes('aria-label')).toBe('More, 3 new');
    expect(written(menu().element)).toBe('3More');

    await menu().trigger('click');
    await flushPromises();
    expect(link('/inquiries').getAttribute('aria-label')).toBe('Enquiries, 3 new');
    expect(written(link('/inquiries'))).toBe('Enquiries 3');
    expect(link('/calendar').hasAttribute('aria-label')).toBe(false);
  });

  it('marks nothing while every enquiry is answered', async () => {
    await openPhone(0);

    expect(menu().attributes('aria-label')).toBeUndefined();
    expect(written(menu().element)).toBe('More');

    await menu().trigger('click');
    await flushPromises();
    expect(link('/inquiries').hasAttribute('aria-label')).toBe(false);
    expect(written(link('/inquiries'))).toBe('Enquiries');
  });
});
