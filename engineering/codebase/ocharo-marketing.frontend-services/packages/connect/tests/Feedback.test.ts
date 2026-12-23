import { afterEach, beforeEach, describe, expect, it, vi, type MockInstance } from 'vitest';
import { effectScope, ref } from 'vue';

import { integrationError, integrationIdentityChanged } from '../src/session';
import { feedbackBus, notifyError, useErrorChannel, useErrorToast } from '../src/Feedback';

let notify: MockInstance<typeof feedbackBus.notify>;
beforeEach(() => {
  notify = vi.spyOn(feedbackBus, 'notify');
});

afterEach(() => {
  integrationIdentityChanged.value = false;
  integrationError.value = '';
});

/** The failure texts reported so far. */
const reported = () => notify.mock.calls.map(([notice]) => notice.description);

describe('failure toasts', () => {
  it('reports the same text again when it is cleared and set in one go', () => {
    const scope = effectScope();
    const error = ref<string | null>(null);
    scope.run(() => useErrorToast(error));
    for (let attempt = 0; attempt < 2; attempt++) {
      error.value = null;
      error.value = 'Enter a title.';
    }
    expect(reported()).toEqual(['Enter a title.', 'Enter a title.']);
    expect(error.value).toBe('Enter a title.');
    scope.stop();
  });

  it('reports every failure an app-wide channel receives, the same text included', () => {
    const scope = effectScope();
    const error = ref<string | null>('Raised before the frame mounted.');
    scope.run(() => useErrorChannel(error));
    error.value = 'Enter a title.';
    error.value = 'Enter a title.';
    expect(reported()).toEqual(['Raised before the frame mounted.', 'Enter a title.', 'Enter a title.']);
    expect(error.value).toBeNull();
    scope.stop();
    error.value = 'After the frame.';
    expect(reported()).toHaveLength(3);
  });

  it('reports an event-style failure each time it is called', () => {
    notifyError('Choose a date.');
    notifyError('Choose a date.');
    expect(reported()).toEqual(['Choose a date.', 'Choose a date.']);
    expect(notify).toHaveBeenLastCalledWith(expect.objectContaining({ tone: 'danger' }));
  });

  it('says nothing about the earlier person’s acts once another one signed in, but what the session says', () => {
    integrationError.value = 'Your Ocharo account changed.';
    integrationIdentityChanged.value = true;
    notifyError('Source “Private title” needs an https:// address.');
    expect(reported()).toEqual([]);
    notifyError('Your Ocharo account changed.');
    expect(reported()).toEqual(['Your Ocharo account changed.']);
  });
});
