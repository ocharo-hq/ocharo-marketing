import { Guid } from '@wod-sdk-beta/fe/foundation/identifiers';
import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';
import type { Result } from '@wod-sdk-beta/fe/foundation/results';

import { RefusalExtensions, RefusalReason } from './RefusalExtensions';

/** @internal Represents one thing a person asked for, until its outcome is known. */
interface Intent {
  readonly input: string;
  readonly operationId: string;
}

/** @internal The refusals after which the same request is a new one. */
const EndedReasons: readonly (string | null)[] = [RefusalReason.OperationReused, RefusalReason.OperationUnknown];

/** Creates the memory of what was asked for and not answered yet, so that a repeated request is never done twice. */
export function createIntents() {
  const open = new Map<string, Intent>();

  /** Sends a write under its intent's id: the same input keeps it until an answer settles it, another one is new. */
  return async function once<T>(
    act: string,
    input: unknown,
    send: (operationId: string) => Promise<Result<T, ApiFailure>>,
  ): Promise<Result<T, ApiFailure>> {
    const content = JSON.stringify(input);
    const known = open.get(act);
    const intent = known?.input === content ? known : { input: content, operationId: Guid.createV4() };
    open.set(act, intent);
    const result = await send(intent.operationId);
    const isSettled = result.ok || EndedReasons.includes(RefusalExtensions.reasonOf(result.failure));
    if (isSettled && open.get(act) === intent) open.delete(act);
    return result;
  };
}
