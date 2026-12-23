<script setup lang="ts">
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';
import { computed } from 'vue';
import StatusIndicator from '../common/StatusIndicator.vue';
import { useMarketingWorkspace } from '../../application/common';
import { type ConnectionModel } from '../../domain/marketing';
const { t: ui, formatDate, formatNumber } = useUiLocale();

/** @internal The English source of who may read a channel account. */
const ApproversOnly = 'Only people with approval access can verify a channel account.';

/** Separates configuration, verified destination and execution permission. */
defineOptions({ name: 'ConnectionReadiness' });
const props = defineProps<{ connection: ConnectionModel }>();
const desk = useMarketingWorkspace();
const { approvalRefusal } = useRights(ApproversOnly);
const canVerify = computed(
  () =>
    desk.workspace.value?.deliverySettings?.accountVerificationEnabled === true && props.connection.canVerify === true,
);
/** What the button does, or why it cannot. */
const note = computed(() => {
  if (approvalRefusal.value) return approvalRefusal.value;
  return canVerify.value
    ? 'This button reads channel data. It does not send a post.'
    : 'External account verification is unavailable. Configuration does not authorize delivery.';
});
/** Reads the account from the channel, and tells how many queued posts wait for a new review because it changed. */
async function verify() {
  if (!canVerify.value) return;
  const result = await desk.verifyConnection(props.connection.id);
  if (!result.ok) return;
  const checked = 'The channel account and destination status were checked.';
  const { heldCount = 0 } = result.value;
  desk.notice.value = heldCount
    ? `${checked} Queued posts held until you review them again: ${formatNumber(heldCount)}.`
    : checked;
}
</script>
<template>
  <div class="mt-4 rounded-xl border border-border bg-muted/30 p-4">
    <dl class="grid grid-cols-[1fr_auto] gap-x-3 gap-y-3 text-xs">
      <dt>{{ ui('Account and destination') }}</dt>
      <dd><StatusIndicator :status="connection.verificationStatus ?? 'not-verified'" /></dd>
      <dt>{{ ui('Automatic delivery') }}</dt>
      <dd>
        {{
          connection.executionEnabled && desk.workspace.value?.deliverySettings?.publishingEnabled
            ? ui('Enabled')
            : ui('Disabled')
        }}
      </dd>
      <dt>{{ ui('Read metrics') }}</dt>
      <dd>
        {{
          connection.metricReadsEnabled && desk.workspace.value?.deliverySettings?.metricReadsEnabled
            ? ui('Enabled')
            : ui('Disabled')
        }}
      </dd>
    </dl>
    <div v-if="connection.displayName || connection.destinationId" class="mt-4 border-t border-border pt-3">
      <p class="text-sm font-semibold">{{ connection.displayName }}</p>
      <p class="mt-1 break-all text-xs leading-6 text-muted-foreground">
        {{ ui('Account:') }} {{ connection.accountId ?? ui('Unverified') }} {{ ui('· Destination:') }}
        {{ connection.destinationId ?? ui('Unverified') }}
      </p>
      <p v-if="connection.verifiedAt" class="mt-1 text-[11px] text-muted-foreground">
        {{ ui('Checked:') }}
        {{ formatDate(connection.verifiedAt, { hour: '2-digit', minute: '2-digit' }) }} ·
        {{ connection.connectionRevision }}{{ ui(' connection') }}
      </p>
    </div>
    <p v-if="connection.safeMessage" class="mt-3 text-xs leading-6 text-muted-foreground">
      {{ ui(connection.safeMessage) }}
    </p>
    <RightsButton
      needs="approve"
      :approvers-only="ApproversOnly"
      class="mt-4 min-h-11 lg:min-h-0"
      size="sm"
      variant="outline"
      :is-disabled="!canVerify || desk.busy.value !== null"
      :is-loading="desk.busy.value === 'verify'"
      @click="verify"
      >{{ ui('Verify account') }}</RightsButton
    >
    <p class="mt-2 text-[11px] leading-5 text-muted-foreground">{{ ui(note) }}</p>
  </div>
</template>
