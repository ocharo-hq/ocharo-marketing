import { FailureExtensions } from '@ocharomarketing/connect/FailureExtensions';
import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';

/** Defines the refusals a page answers by itself instead of showing the API's sentence alone. */
export const RefusalReason = {
  /** Refers to a plan that stands at another time than the person saw. */
  ScheduleChanged: 'schedule_changed',
  /** Refers to a plan somebody cancelled. */
  PlanCancelled: 'plan_cancelled',
  /** Refers to a delivery that began or ended. */
  DeliveryStarted: 'delivery_started',
  /** Refers to an operation id that already names other input. */
  OperationReused: 'operation_reused',
  /** Refers to an operation whose first request still runs. */
  OperationRunning: 'operation_running',
  /** Refers to a paid operation whose outcome is lost for good. */
  OperationUnknown: 'operation_unknown',
} as const;

/** @internal The refusals that come before a write is even looked at. */
const UnreadStatuses: readonly number[] = [401, 403, 408, 429];

/** Extends a refused request with the API's reason for it. */
export const RefusalExtensions = {
  /** Reads the API's name for a refusal; `null` when it gives none. */
  reasonOf({ problem }: ApiFailure): string | null {
    return typeof problem?.reason === 'string' ? problem.reason : null;
  },

  /** Reads where a plan stands that was moved meanwhile; `null` for any other refusal. */
  movedTo(failure: ApiFailure): string | null {
    const time = failure.problem?.scheduledAt;
    const isMoved = RefusalExtensions.reasonOf(failure) === RefusalReason.ScheduleChanged;
    return isMoved && typeof time === 'string' ? time : null;
  },

  /** Tells whether the outcome of a paid operation is lost for good, so that a repeat is a new one. */
  isLost(failure: ApiFailure): boolean {
    return RefusalExtensions.reasonOf(failure) === RefusalReason.OperationUnknown;
  },

  /** Tells whether the API looked at the write and surely stored nothing of it. */
  isFinal(failure: ApiFailure): boolean {
    const { status } = failure;
    if (status < 400 || UnreadStatuses.includes(status) || FailureExtensions.isUnheard(failure)) return false;
    return status < 500 && RefusalExtensions.reasonOf(failure) !== RefusalReason.OperationRunning;
  },
} as const;
