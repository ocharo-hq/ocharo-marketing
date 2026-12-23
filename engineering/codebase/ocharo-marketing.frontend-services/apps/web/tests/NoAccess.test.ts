import { afterEach, expect, it, vi } from 'vitest';
import type { VueWrapper } from '@vue/test-utils';

import { mountMarketing } from './helpers/MarketingApp';

let wrapper: VueWrapper | undefined;

afterEach(() => {
  wrapper?.unmount();
  wrapper = undefined;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

it('tells a person of another organization that the account has no access', async () => {
  const refusal = { title: 'This account is not a member of the Ocharo organization', status: 403 };
  wrapper = (await mountMarketing('/', { workspaceRefusal: { ...refusal, code: 'organization_access_required' } }))
    .wrapper;

  const main = wrapper.get('main').text();
  expect(main).toContain('This account has no access. Sign in with an account of the Ocharo organization.');
  expect(main).not.toContain('Unable to connect to the workspace.');
  expect(document.body.textContent).not.toContain('Your edits are preserved');
});
