import { TashkentExtensions } from '@ocharomarketing/connect/TashkentExtensions';
import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';

import type { ScheduleModel, WorkspaceModel } from '../../domain/marketing';
import { deliveriesApi } from '../../integration/deliveries';
import { RefusalExtensions, RefusalReason, useMarketingWorkspace } from '../common';

/** Represents how a move ended: `isOver` when nothing is left to decide, else where the plan stands now. */
export interface MoveOutcome {
  readonly isOver: boolean;
  readonly standsAt: string;
}

/** @internal The status of a plan somebody withdrew. */
const CancelledStatus = 'cancelled';
/** @internal The refusals after which a plan never moves again. */
const FinalReasons: readonly (string | null)[] = [RefusalReason.PlanCancelled, RefusalReason.DeliveryStarted];

/** Manages the move and the withdrawal of a plan nothing was sent for; both name the time the person saw. */
export function usePlanActs() {
  const desk = useMarketingWorkspace();

  /** Finds a plan on the desk that a write without an answer changed after all. */
  function recover(id: string, isDone: (plan: ScheduleModel) => boolean) {
    return ({ schedules }: WorkspaceModel) => schedules.find((plan) => plan.id === id && isDone(plan));
  }

  function isOver(failure: ApiFailure): boolean {
    return failure.status === 404 || FinalReasons.includes(RefusalExtensions.reasonOf(failure));
  }

  /** Moves a plan that stands at `seenAt` to a Tashkent time. */
  async function move({ id }: ScheduleModel, seenAt: string, wallTime: string): Promise<MoveOutcome> {
    const instant = TashkentExtensions.toInstant(wallTime);
    if (!instant) {
      desk.error.value = 'Choose a date and time.';
      return { isOver: false, standsAt: seenAt };
    }
    const result = await desk.execute('move', () => deliveriesApi.moveSchedule(id, instant, seenAt), {
      isRepeatable: true,
      recover: recover(id, ({ scheduledAt }) => Date.parse(scheduledAt) === Date.parse(instant)),
    });
    if (!result.ok)
      return { isOver: isOver(result.failure), standsAt: RefusalExtensions.movedTo(result.failure) ?? seenAt };
    const breach = result.value.limitBreaches?.[0];
    desk.notice.value = breach ? `Plan moved. The post still breaks a limit: ${breach.message}` : 'Plan moved.';
    return { isOver: true, standsAt: result.value.scheduledAt };
  }

  /** Withdraws a plan as the person saw it; `done` tells them what that means for it. */
  async function cancel({ id, scheduledAt }: ScheduleModel, done: string): Promise<void> {
    const result = await desk.execute('cancel', () => deliveriesApi.cancelSchedule(id, scheduledAt), {
      isRepeatable: true,
      planId: id,
      recover: recover(id, ({ status }) => status === CancelledStatus),
    });
    if (result.ok) desk.notice.value = done;
  }

  return { move, cancel };
}
