import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';

/** @internal The codes of a request that got no answer that could be read. */
const UnheardCodes: readonly string[] = ['transport', 'timeout', 'protocol'];
/** @internal The statuses of a server that broke off or was not waited for. */
const UnheardStatuses: readonly number[] = [500, 504];
/** @internal The status a gateway answers without a word, and an API with the reason its provider failed. */
const BadGatewayStatus = 502;

/** Extends a failed request with what it proves. */
export const FailureExtensions = {
  /** Tells whether a write may be done all the same: nothing answered, or nobody who knows. */
  isUnheard({ code, status, problem }: Pick<ApiFailure, 'code' | 'status' | 'problem'>): boolean {
    return UnheardCodes.includes(code) || UnheardStatuses.includes(status) || (status === BadGatewayStatus && !problem);
  },
} as const;
