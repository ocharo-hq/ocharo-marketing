import { AntiforgeryDefaults, ProblemDetailsExtensions } from '@wod-sdk-beta/fe/foundation/http';

/** Represents what a failed request's message is read from; an SDK `ApiFailure` fits as it is. */
export interface RequestFailure {
  readonly code: string;
  readonly status: number;
  /** The API's problem-details body. */
  readonly problem?: Readonly<Record<string, unknown>> | null;
  /** The answer's headers; `Retry-After` names the wait. */
  readonly headers?: Readonly<Record<string, string>>;
}

/** @internal The copy for a failure nobody can act on but by trying again. */
const RetryMessage = 'The request could not complete. Your edits are preserved; try again.';
/** @internal What is true of a refusal the API gave no text for, by its problem code. */
const CodeMessages: Readonly<Record<string, string>> = {
  approval_permission_required: 'Only people with approval access can do this. Your edits are preserved.',
  edit_permission_required: 'Only people with editing access can do this. Your edits are preserved.',
  organization_access_required: 'This account has no access. Sign in with an account of the Ocharo organization.',
};
/** @internal What is true of a refusal without a text or a known code, by status; the API explains only these. */
const StatusMessages: Readonly<Record<number, string>> = {
  400: 'Review the entered values. Your edits are preserved.',
  403: 'Your access changed. Your edits are preserved.',
  404: 'This item is unavailable. Your edits are preserved.',
  409: 'This operation no longer matches the current state. Your data is preserved; check the status.',
  413: 'This is too large to send. Choose a smaller file or shorten the text.',
  422: 'Review the entered values. Your edits are preserved.',
  429: 'Too many requests at once. Your edits are preserved.',
  503: 'The service is not available now. Your edits are preserved; try again shortly.',
};

/** @internal Reads why the API refused: its first field message, else its detail, never a bare title. */
function refusalReason({ problem }: RequestFailure): string | undefined {
  return problem ? ProblemDetailsExtensions.text({ ...problem, title: undefined }) : undefined;
}

/** @internal The wait a refused request names in seconds or as a date, in words; `null` when it names none. */
function retryWait({ headers = {} }: RequestFailure): string | null {
  const named = Object.entries(headers).find(([name]) => name.toLowerCase() === 'retry-after')?.[1];
  if (!named) return null;
  const seconds = Math.ceil(/^\d+$/.test(named) ? Number(named) : (Date.parse(named) - Date.now()) / 1000);
  if (!(seconds > 0)) return null;
  const [count, unit] = seconds < 100 ? [seconds, 'second'] : [Math.ceil(seconds / 60), 'minute'];
  return `${count} ${unit}${count === 1 ? '' : 's'}`;
}

/** Returns display-safe copy for a failed request; an empty string stays quiet. */
export function requestFailureMessage(failure: RequestFailure): string {
  const { code, status, problem } = failure;
  // The session's own notice reports its expiry.
  if (code === 'cancelled' || status === 401) return '';
  const general = StatusMessages[status];
  if (!general || problem?.code === AntiforgeryDefaults.rejectionCode) return RetryMessage;
  const message = refusalReason(failure) ?? CodeMessages[String(problem?.code)] ?? general;
  const wait = retryWait(failure);
  return wait ? `${message} You can try again in ${wait}.` : message;
}
