import { ref, shallowRef } from 'vue';

import { ConfirmedOutcomeType, type PublicationOperationModel, type WorkspaceModel } from '../../domain/marketing';
import { deliveriesApi } from '../../integration/deliveries';
import { useMarketingWorkspace } from '../common';

/** Represents the answer an operator is about to give for one delivery. */
export interface DeliveryAnswer {
  readonly operationId: string;
  readonly scheduleId: string;
  readonly outcome: ConfirmedOutcomeType;
}

/** Manages the operator's word on a delivery whose outcome is unknown. */
export function useDeliverySettlement(operation: () => PublicationOperationModel | undefined) {
  const desk = useMarketingWorkspace();
  /** The answer waiting for its confirmation, `null` while no question is open. */
  const answer = shallowRef<DeliveryAnswer | null>(null);
  /** The post's address or id, for a sent post. */
  const post = ref('');
  /** Why the API refused the last answer. */
  const refusal = ref('');

  /** Opens the question on the delivery on screen. */
  function begin(outcome: ConfirmedOutcomeType): void {
    const current = operation();
    if (!current?.canConfirm) return;
    answer.value = { operationId: current.id, scheduleId: current.scheduleId, outcome };
    refusal.value = '';
  }

  function dismiss(): void {
    answer.value = null;
    refusal.value = '';
  }

  /** Finds the delivery an answer settled although nothing said so. */
  function findSettled(
    { publicationOperations }: WorkspaceModel,
    { operationId, outcome }: DeliveryAnswer,
  ): PublicationOperationModel | undefined {
    return publicationOperations?.find(
      ({ id, receipt }) => id === operationId && receipt?.confirmation?.outcome === outcome,
    );
  }

  /** Sends the answer; the typed address stays when it is refused. */
  async function settle(): Promise<void> {
    const given = answer.value;
    if (!given || desk.busy.value !== null) return;
    const isSent = given.outcome === ConfirmedOutcomeType.Sent;
    if (isSent && !post.value.trim()) {
      refusal.value = 'Enter the address or id of the post.';
      return;
    }
    refusal.value = '';
    const result = await desk.execute(
      'confirm',
      () =>
        deliveriesApi.confirmPublication(given.scheduleId, {
          operationId: given.operationId,
          outcome: given.outcome,
          ...(isSent ? { post: post.value.trim() } : {}),
        }),
      { planId: given.scheduleId, recover: (workspace) => findSettled(workspace, given) },
    );
    if (result.ok) {
      desk.notice.value = isSent
        ? 'The delivery is settled: the post went out.'
        : 'The delivery is settled: the post did not go out. Nothing is sent until you queue it again.';
      post.value = '';
      dismiss();
      return;
    }
    refusal.value = desk.writeFailureMessage(result.failure);
  }

  return { answer, post, refusal, begin, dismiss, settle };
}
