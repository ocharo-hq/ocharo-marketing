<script setup lang="ts">
import { useTemplateRef, watch } from 'vue';
import { Button, LoadMoreButton } from '@wod-sdk-beta/fe/presentation/actions';
import { DataRegion, SkeletonState } from '@wod-sdk-beta/fe/presentation/feedback';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useInquiryActivity } from '../../../application/inquiries';
import { InquiryStatusLabels } from '../../../domain/marketing';

/** Defines props for the recorded follow-ups of one enquiry. */
interface InquiryActivityPanelProps {
  readonly inquiryId: string;
  /** The enquiry's stored revision; a new one reads the history again. */
  readonly revision: number;
}

/** Renders who changed an enquiry, when, and what each change left. */
defineOptions({ name: 'InquiryActivityPanel' });
const props = defineProps<InquiryActivityPanelProps>();
const { t, formatWhen } = useUiLocale();
const list = useTemplateRef<HTMLElement>('list');
const loader = useInquiryActivity(() => props.inquiryId, list);
/** Reads the history again once a save added to it. */
watch(
  () => props.revision,
  () => void loader.refresh(),
);
</script>

<template>
  <DataRegion
    v-bind="loader.region.value"
    :empty-title="t('No recorded changes yet. Earlier notes remain on the enquiry.')"
    :unavailable-title="t('The activity is unavailable right now.')"
    :loading-label="t('Loading activity…')"
    @retry="loader.refresh"
  >
    <template #retry="{ retry }">
      <Button variant="outline" class="min-h-11" @click="retry">{{ t('Retry') }}</Button>
    </template>
    <template #skeleton>
      <div class="space-y-3" aria-hidden="true">
        <div v-for="row in 2" :key="row" class="space-y-2 rounded-xl bg-muted p-4">
          <SkeletonState class="h-5 w-2/3" /><SkeletonState class="h-4 w-1/2" /><SkeletonState class="h-5 w-full" />
        </div>
      </div>
    </template>
    <ol ref="list" class="space-y-3">
      <li
        v-for="(entry, index) in loader.items.value"
        :key="entry.revision"
        v-bind="loader.itemAttrs(index)"
        class="rounded-xl bg-muted p-4 text-sm"
      >
        <p class="break-words font-semibold">
          {{
            t('Revision {revision} · {status} · {date}', {
              revision: entry.revision,
              status: t(InquiryStatusLabels[entry.status]),
              date: formatWhen(entry.recordedAt),
            })
          }}
        </p>
        <p class="mt-1 break-words text-xs text-muted-foreground">
          {{
            t('Recorded by {actor} · Owner: {owner}', {
              actor: entry.actor,
              owner: entry.assignedTo ?? t('Unassigned'),
            })
          }}
        </p>
        <p v-if="entry.followUpAt" class="mt-2">
          {{ t('Follow-up: {date}', { date: formatWhen(entry.followUpAt) }) }}
        </p>
        <p v-if="entry.nextStep" class="mt-2 whitespace-pre-wrap break-words">
          {{ t('Next: {step}', { step: entry.nextStep }) }}
        </p>
        <p v-if="entry.note" class="mt-2 whitespace-pre-wrap break-words">{{ entry.note }}</p>
      </li>
    </ol>
    <LoadMoreButton :loader="loader" :label="t('Earlier activity')" class="mt-3" />
  </DataRegion>
</template>
