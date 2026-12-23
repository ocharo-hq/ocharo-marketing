<script setup lang="ts">
import { computed, ref, useId } from 'vue';
import { ArrowUpRight, TriangleAlert } from 'lucide-vue-next';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { TextAreaInput, TextInput } from '@wod-sdk-beta/fe/presentation/forms';
import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import SaveConflictAlert from '@ocharomarketing/connect/SaveConflictAlert.vue';
import { TashkentExtensions } from '@ocharomarketing/connect/TashkentExtensions';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { InquiryExtensions, type InquiryEdit } from '../../../application/inquiries';
import {
  InquiryContactMethodLabels,
  InquiryStatus,
  InquiryStatusLabels,
  type InquiryModel,
} from '../../../domain/marketing';
import InquiryActivityPanel from './InquiryActivityPanel.vue';

/** Defines props for one enquiry and the edits on it. */
interface InquiryCardProps {
  readonly edit: InquiryEdit;
  /** The instant follow-ups were judged due at. */
  readonly observedAt?: string;
  /** The piece's name, when Marketing holds it. */
  readonly pieceName?: string;
  /** The public site's address; without one the enquiry's page is not linked. */
  readonly siteUrl?: string;
}

/** @internal The follow-up fields another save can change, in the order they are read. */
const FollowUpLabels = [
  ['status', 'Status'],
  ['assignedTo', 'Follow-up owner'],
  ['followUpAt', 'Follow-up date'],
  ['nextStep', 'Next step'],
  ['note', 'Internal note'],
] as const satisfies readonly (readonly [keyof InquiryModel, string])[];

/** Renders one enquiry with its follow-up form, and the choice when someone else saved it first. */
defineOptions({ name: 'InquiryCard' });
const props = defineProps<InquiryCardProps>();
const emit = defineEmits<{ save: []; keep: [] }>();
const { t, formatWhen } = useUiLocale();
const { editRefusal } = useRights();
const isLocked = computed(() => props.edit.isSaving || editRefusal.value !== null);
const headingId = useId();
const isActivityOpen = ref(false);
const inquiry = computed(() => props.edit.stored);
const form = computed(() => props.edit.form);
const isDue = computed(() => InquiryExtensions.isDue(inquiry.value, props.observedAt));
const sourceUrl = computed(() => InquiryExtensions.sourceUrl(inquiry.value, props.siteUrl));
const statusOptions = computed(() =>
  Object.values(InquiryStatus).map((status) => ({ value: status, label: t(InquiryStatusLabels[status]) })),
);
/** What both people changed, in words. */
const overlaps = computed(() =>
  FollowUpLabels.flatMap(([field, label]) => (props.edit.overlaps.includes(field) ? [label.toLowerCase()] : [])),
);
/** What the other version holds in each field it changed. */
const theirChanges = computed(() => {
  const theirs = props.edit.conflict;
  if (!theirs) return [];
  return FollowUpLabels.filter(([field]) => props.edit.conflictFields.includes(field)).map(([field, label]) => ({
    field,
    label,
    value: describe(field, theirs),
  }));
});

/** Reads one follow-up field as the operator sees it. */
function describe(field: (typeof FollowUpLabels)[number][0], version: InquiryModel): string {
  if (field === 'status') return t(InquiryStatusLabels[version.status]);
  if (field === 'followUpAt') return formatWhen(version.followUpAt);
  return version[field] ?? '—';
}

/** Reads the typed Tashkent time; a cleared or unfinished one is no date. */
function schedule(event: Event): void {
  props.edit.schedule(TashkentExtensions.toInstant((event.target as HTMLInputElement).value));
}
</script>

<template>
  <article class="min-w-0 rounded-2xl border border-border bg-card p-5 sm:p-6" :aria-labelledby="headingId">
    <div class="flex flex-wrap justify-between gap-3">
      <h2 :id="headingId" class="min-w-0 break-words font-editorial text-2xl">{{ inquiry.name }}</h2>
      <time class="text-xs text-muted-foreground" :datetime="inquiry.createdAt">{{
        formatWhen(inquiry.createdAt)
      }}</time>
    </div>
    <p class="mt-2 break-words font-semibold">
      {{ t(InquiryContactMethodLabels[inquiry.contactMethod]) }} · {{ inquiry.contact }}
    </p>
    <p class="my-4 whitespace-pre-wrap break-words">{{ inquiry.message }}</p>
    <div class="flex flex-wrap items-center gap-x-4">
      <p class="min-w-0 break-words text-sm">
        {{ inquiry.productId === null ? t('General enquiry') : (props.pieceName ?? inquiry.productId) }}
      </p>
      <a
        v-if="sourceUrl"
        :href="sourceUrl"
        target="_blank"
        rel="noopener noreferrer"
        class="inline-flex min-h-11 items-center gap-1 text-sm font-semibold text-primary hover:underline"
        >{{ inquiry.productId === null ? t('Open the page it came from') : t('Open the piece')
        }}<Icon :icon="ArrowUpRight" :size="15"
      /></a>
    </div>
    <p
      v-if="inquiry.isProductUnverified"
      class="mb-3 flex items-start gap-2 rounded-xl bg-warning-soft p-3 text-sm text-warning-soft-foreground"
    >
      <Icon :icon="TriangleAlert" :size="16" class="mt-0.5 shrink-0" />
      {{ t('The catalogue was down when this came in, so the piece is not confirmed. Check it before you answer.') }}
    </p>
    <p class="break-words text-xs text-muted-foreground">
      {{ t('{path} · Reference {id}', { path: inquiry.sourcePath, id: inquiry.id }) }}
    </p>
    <p v-if="isDue" class="mt-3 text-sm font-semibold text-primary">
      {{ t('Follow-up due · {date}', { date: formatWhen(inquiry.followUpAt) }) }}
    </p>
    <SaveConflictAlert
      v-if="props.edit.conflict"
      class="mt-5"
      title="Someone else saved this enquiry first"
      :overlaps="overlaps"
      :keep-refusal="editRefusal"
      :is-busy="props.edit.isSaving"
      @keep="emit('keep')"
      @take="props.edit.takeTheirs"
    />
    <dl v-if="theirChanges.length" class="mt-3 space-y-2 rounded-xl bg-muted p-4 text-sm">
      <div v-for="change in theirChanges" :key="change.field">
        <dt class="text-xs text-muted-foreground">{{ t('{field}, saved there', { field: t(change.label) }) }}</dt>
        <dd class="whitespace-pre-wrap break-words">{{ change.value }}</dd>
      </div>
    </dl>
    <form v-if="form" class="mt-5" @submit.prevent="emit('save')">
      <fieldset :disabled="isLocked" class="grid gap-4 sm:grid-cols-2">
        <label class="block min-w-0 text-xs font-semibold"
          >{{ t('Status') }}
          <MarketingSelect
            :model-value="form.status"
            class="mt-2 min-h-11 w-full"
            :label="t('Status')"
            :options="statusOptions"
            :disabled="isLocked"
            @update:model-value="props.edit.setStatus"
          />
        </label>
        <label class="block min-w-0 text-xs font-semibold"
          >{{ t('Follow-up owner (name)') }}
          <TextInput
            :model-value="form.assignedTo ?? ''"
            :maxlength="100"
            class="mt-2 min-h-11"
            :placeholder="t('Assign a person')"
            @update:model-value="props.edit.write('assignedTo', $event)"
          />
        </label>
        <label class="block min-w-0 text-xs font-semibold"
          >{{ t('Follow-up date · Tashkent time') }}
          <input
            :value="TashkentExtensions.toWallTime(form.followUpAt)"
            type="datetime-local"
            min="2000-01-01T05:00"
            max="2100-12-31T23:59"
            class="mt-2 block min-h-11 w-full min-w-0 rounded-xl border border-border bg-background px-3 text-sm"
            @input="schedule"
          />
          <span class="mt-2 block font-normal text-muted-foreground">{{
            t('Optional. It needs an owner and a next step. Clear it before closing.')
          }}</span>
        </label>
        <label class="block min-w-0 text-xs font-semibold"
          >{{ t('Next step') }}
          <TextAreaInput
            :model-value="form.nextStep ?? ''"
            :maxlength="500"
            :rows="2"
            class="mt-2"
            :placeholder="t('What should this person do?')"
            @update:model-value="props.edit.write('nextStep', $event)"
          />
        </label>
        <label class="block min-w-0 text-xs font-semibold sm:col-span-2"
          >{{ t('Internal note') }}
          <TextAreaInput
            :model-value="form.note ?? ''"
            :maxlength="3000"
            :rows="3"
            class="mt-2"
            @update:model-value="props.edit.write('note', $event)"
          />
        </label>
      </fieldset>
      <div class="mt-4 flex flex-wrap items-center gap-3">
        <RightsButton
          needs="edit"
          type="submit"
          class="min-h-11"
          :is-loading="props.edit.isSaving"
          :is-disabled="props.edit.isSaving || !props.edit.isDirty || props.edit.conflict !== null"
          >{{ t('Save update') }}</RightsButton
        >
        <template v-if="props.edit.isDirty && !props.edit.conflict">
          <Button
            type="button"
            variant="ghost"
            class="min-h-11"
            :is-disabled="props.edit.isSaving"
            @click="props.edit.discard"
            >{{ t('Discard changes') }}</Button
          >
          <p class="text-xs text-warning">{{ t('Unsaved changes') }}</p>
        </template>
      </div>
    </form>
    <div class="mt-5 border-t border-border pt-4">
      <Button
        variant="outline"
        class="min-h-11"
        :aria-expanded="isActivityOpen"
        @click="isActivityOpen = !isActivityOpen"
        >{{ isActivityOpen ? t('Hide activity') : t('View activity') }}</Button
      >
      <InquiryActivityPanel v-if="isActivityOpen" class="mt-4" :inquiry-id="inquiry.id" :revision="inquiry.revision" />
    </div>
  </article>
</template>
