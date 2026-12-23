import { describe, expect, it } from 'vitest';
import { ApiFailureFactory } from '@wod-sdk-beta/fe/foundation/http';

import { FailureExtensions } from '../src/FailureExtensions';

const answered = (status: number, problem?: object) => ({
  ...ApiFailureFactory.create('http', new Response(null, { status })),
  ...(problem ? { problem: problem as never } : {}),
});

describe('a write nobody heard the end of', () => {
  it.each([
    ['nothing answered', ApiFailureFactory.create('transport'), true],
    ['nothing answered in time', ApiFailureFactory.create('timeout'), true],
    ['an answer that is no answer of the API', ApiFailureFactory.create('protocol'), true],
    ['a server that broke off', answered(500), true],
    ['a gateway that did not wait', answered(504), true],
    ['a gateway without the API', answered(502), true],
    ['a provider’s failure the API tells', answered(502, { detail: 'The channel is unavailable.' }), false],
    ['a refusal', answered(409), false],
    ['a server that takes nothing now', answered(503), false],
  ])('%s', (_name, failure, isUnheard) => {
    expect(FailureExtensions.isUnheard(failure)).toBe(isUnheard);
  });
});
