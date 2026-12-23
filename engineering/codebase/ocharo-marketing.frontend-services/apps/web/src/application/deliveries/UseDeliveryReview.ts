import { computed, onScopeDispose, ref, shallowRef, watch } from 'vue';
import { FailureExtensions } from '@ocharomarketing/connect/FailureExtensions';

import {
  DeliveryExtensions,
  type ChannelBreachModel,
  type ConnectionModel,
  type DraftModel,
  type ScheduleModel,
} from '../../domain/marketing';
import { deliveriesApi } from '../../integration/deliveries';
import { AssetLookupExtensions, type ShownAsset } from '../assets';
import { RefusalExtensions, useMarketingWorkspace } from '../common';
import { useNow } from './UseNow';
import { usePlanDraft } from './UsePlanDraft';
import { useSnapshotConfirmation } from './UseSnapshotConfirmation';

/** Represents exactly what an operator reads before authorizing a delivery. */
export interface DeliveryReview {
  readonly draft: DraftModel;
  readonly connection: ConnectionModel;
  readonly assets: readonly ShownAsset[];
  readonly dueAt: string;
}

/** Manages the review that authorizes one plan's delivery; only what was shown can be queued. */
export function useDeliveryReview(plan: () => ScheduleModel) {
  const desk = useMarketingWorkspace();
  const now = useNow();
  const planDraft = usePlanDraft(plan);
  const review = shallowRef<DeliveryReview | null>(null);
  /** The channel limits the post breaks, `null` until the API answered. */
  const breaches = shallowRef<readonly ChannelBreachModel[] | null>(null);
  const hasLimitsFailed = ref(false);
  /** Why the last queue action is not known to be done. */
  const refusal = ref('');
  /** Whether the last queue action brought no answer, so the post may be queued all the same. */
  const isUnheard = ref(false);
  /** Whether the last queue action met a plan somebody moved; the review shows its new time. */
  const isMoved = ref(false);
  /** Where the API said the plan stands, until the page's own copy says so. */
  const standsAt = shallowRef<string | null>(null);
  watch([() => plan().id, () => plan().scheduledAt], () => (standsAt.value = null), { flush: 'sync' });
  /** The plan at the newest time known. */
  const standing = computed(() => (standsAt.value ? { ...plan(), scheduledAt: standsAt.value } : plan()));
  const blockers = computed(() =>
    DeliveryExtensions.blockers(desk.workspace.value, standing.value, planDraft.value, now.value),
  );
  /** Whether the reviewed post goes out as soon as it is queued. */
  const isImmediate = computed(
    () => review.value !== null && DeliveryExtensions.isPastDue(review.value.dueAt, now.value),
  );
  const confirmation = useSnapshotConfirmation(
    () => DeliveryExtensions.reviewKey(desk.workspace.value, standing.value, planDraft.value),
    () => blockers.value.length === 0 && breaches.value?.length === 0,
  );
  // A review torn down with its row shows nothing any more.
  onScopeDispose(confirmation.dismiss);

  /** Asks the API which limits of the plan's channel the reviewed post breaks. */
  async function checkLimits(): Promise<void> {
    const reviewed = review.value;
    if (!reviewed) return;
    breaches.value = null;
    hasLimitsFailed.value = false;
    const result = await deliveriesApi.getDraft(reviewed.draft.id);
    if (review.value !== reviewed) return;
    if (!result.ok) {
      hasLimitsFailed.value = true;
      return;
    }
    // A revision saved elsewhere is not the one on screen; the reloaded desk withdraws this review.
    if (result.value.revision !== reviewed.draft.revision) await desk.refresh(true);
    else breaches.value = (result.value.limitBreaches ?? []).filter((item) => item.channel === plan().channel);
  }

  /** Opens the review on a copy of the current post, account and time. */
  function begin(): void {
    const workspace = desk.workspace.value;
    const { channel, scheduledAt } = standing.value;
    const draft = planDraft.value;
    const connection = workspace?.connections.find((item) => item.id === channel);
    if (!workspace || !draft || !connection || blockers.value.length) return;
    review.value = structuredClone({
      draft,
      connection,
      assets: draft.mediaIds.map((id) => AssetLookupExtensions.find(workspace, id)),
      dueAt: scheduledAt,
    });
    clearOutcome();
    confirmation.begin();
    void checkLimits();
  }

  function clearOutcome(): void {
    refusal.value = '';
    isUnheard.value = false;
    isMoved.value = false;
  }

  /** Queues the reviewed post at the time on screen; a retry after a lost answer names the same operation. */
  async function queue(): Promise<void> {
    const reasons = DeliveryExtensions.blockers(desk.workspace.value, standing.value, planDraft.value, Date.now());
    if (reasons.length) {
      desk.error.value = reasons.join(' ');
      return;
    }
    const operationId = confirmation.authorizedOperationId();
    if (!operationId || !review.value) return;
    clearOutcome();
    const request = {
      expectedDraftRevision: review.value.draft.revision,
      connectionId: review.value.connection.id,
      expectedConnectionRevision: review.value.connection.connectionRevision ?? 0,
      expectedScheduledAt: review.value.dueAt,
      operationId,
    };
    const result = await desk.queuePublication(plan().id, request, () => confirmation.isOpen.value);
    if (result.ok) {
      desk.notice.value = isImmediate.value
        ? 'The reviewed post is queued. It goes out right away.'
        : 'The reviewed post is queued. It goes out at the planned time.';
      confirmation.dismiss();
      return;
    }
    const movedTo = RefusalExtensions.movedTo(result.failure);
    if (movedTo) {
      // Nothing was queued; the new time takes a new authorization.
      standsAt.value = movedTo;
      begin();
      isMoved.value = true;
      return;
    }
    refusal.value = desk.writeFailureMessage(result.failure, true);
    isUnheard.value = FailureExtensions.isUnheard(result.failure);
  }

  return {
    review,
    blockers,
    breaches,
    hasLimitsFailed,
    refusal,
    isUnheard,
    isMoved,
    standing,
    isImmediate,
    confirmation,
    begin,
    checkLimits,
    queue,
  };
}
