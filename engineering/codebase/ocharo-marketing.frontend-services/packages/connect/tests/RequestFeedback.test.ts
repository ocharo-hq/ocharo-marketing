import { describe, expect, it } from 'vitest';

import { requestFailureMessage } from '../src/RequestFeedback';

const Generic = 'Review the entered values. Your edits are preserved.';

describe('request failure copy', () => {
  it('stays quiet for a cancellation and for the session’s own 401', () => {
    expect(requestFailureMessage({ code: 'cancelled', status: 0 })).toBe('');
    expect(requestFailureMessage({ code: 'http', status: 401 })).toBe('');
    expect(requestFailureMessage({ code: 'http', status: 403 })).not.toBe('');
    expect(requestFailureMessage({ code: 'http', status: 500 })).not.toBe('');
  });

  it.each([400, 422])('shows the API’s own reason when it refuses the values with %i', (status) => {
    const problem = { title: 'Validation failed', detail: 'Before publishing, add: an occasion.' };
    expect(requestFailureMessage({ code: 'http', status, problem })).toBe('Before publishing, add: an occasion.');
  });

  it('prefers the first field message over the detail', () => {
    const problem = { detail: 'Invalid.', errors: { Title: ['Enter a title.'] } };
    expect(requestFailureMessage({ code: 'http', status: 400, problem })).toBe('Enter a title.');
  });

  it('keeps the general copy when the refusal gives no reason', () => {
    expect(requestFailureMessage({ code: 'http', status: 400 })).toBe(Generic);
    expect(requestFailureMessage({ code: 'http', status: 422, problem: null })).toBe(Generic);
    expect(requestFailureMessage({ code: 'http', status: 400, problem: { title: 'Bad Request' } })).toBe(Generic);
  });

  it('shows the reason the API gives for a conflict, never its bare title', () => {
    const stated = { title: 'Conflict', detail: 'The draft changed. Reload it before saving.' };
    expect(requestFailureMessage({ code: 'http', status: 409, problem: stated })).toBe(
      'The draft changed. Reload it before saving.',
    );
    for (const problem of [undefined, null, { title: 'Conflict' }, { title: 'Conflict', detail: '  ' }]) {
      expect(requestFailureMessage({ code: 'http', status: 409, problem })).toContain('current state');
    }
  });

  it.each([
    [403, 'Editing published or scheduled content requires approval permission.'],
    [404, 'This image was deleted.'],
    [413, 'Images must contain 1 byte to 20 MiB.'],
    [429, 'Image processing is busy. Try again shortly.'],
    [503, 'The catalogue cannot be read now.'],
  ])('shows the API’s reason for a %i', (status, detail) => {
    expect(requestFailureMessage({ code: 'http', status, problem: { title: 'Refused', detail } })).toBe(detail);
  });

  it.each([
    [403, { title: 'x', code: 'approval_permission_required' }, 'Only people with approval access'],
    [403, { title: 'x', code: 'edit_permission_required' }, 'Only people with editing access'],
    [403, { title: 'x', code: 'organization_access_required' }, 'This account has no access.'],
    [403, { title: 'x' }, 'Your access changed'],
    [404, null, 'unavailable'],
    [413, null, 'too large'],
    [429, null, 'Too many requests'],
    [503, null, 'not available now'],
  ])('says something true for a %i without one', (status, problem, text) => {
    expect(requestFailureMessage({ code: 'http', status, problem })).toContain(text);
  });

  it('says how long to wait', () => {
    const said = (status: number, wait: string) =>
      requestFailureMessage({ code: 'http', status, headers: { 'retry-after': wait } });
    expect(said(429, '30')).toContain('in 30 seconds');
    expect(said(503, '120')).toContain('in 2 minutes');
    expect(said(429, new Date(Date.now() + 45_000).toUTCString())).toMatch(/in 4\d seconds/);
    expect(said(429, 'soon')).not.toContain('You can try again');
  });

  it('asks for a retry, not a value check, when the session token was stale', () => {
    const problem = { code: 'AntiforgeryValidationFailed', detail: 'The antiforgery token is invalid.' };
    expect(requestFailureMessage({ code: 'http', status: 400, problem })).toContain('try again');
  });

  it('never shows server text for a failure that is not a refusal', () => {
    const problem = { detail: 'Npgsql.PostgresException: 57014' };
    expect(requestFailureMessage({ code: 'http', status: 500, problem })).not.toContain('Npgsql');
  });
});
