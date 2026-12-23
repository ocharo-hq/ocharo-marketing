<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { ArrowUpRight, FileSearch, RefreshCw } from 'lucide-vue-next';
import { useErrorToast } from '@ocharomarketing/connect/Feedback';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import SaveConflictAlert from '@ocharomarketing/connect/SaveConflictAlert.vue';
import { useRights } from '@ocharomarketing/connect/UseRights';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Guid } from '@wod-sdk-beta/fe/foundation/identifiers';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { DataRegion, SkeletonState } from '@wod-sdk-beta/fe/presentation/feedback';
import {
  CheckboxInput,
  SelectPicker,
  SelectPickerContent,
  SelectPickerItem,
  SelectPickerValue,
  TextAreaInput,
} from '@wod-sdk-beta/fe/presentation/forms';

import { useMarketingWorkspace, usePageEdits } from '../../application/common';
import { AssetPictureExtensions, useSourceReview } from '../../application/products';
import { MarketingExtensions, type SourceAnalysisModel } from '../../domain/marketing';
import SelectPickerTrigger from '../common/PickerTrigger.vue';
import StatusIndicator from '../common/StatusIndicator.vue';

/** @internal The longest instruction and the largest images one analysis takes. */
const MaximumPromptLength = 2000;
const MaximumBytes = 12 * 1024 * 1024;
/** @internal The states of a record whose wording a person can review. */
const ReviewableStatuses: readonly SourceAnalysisModel['status'][] = ['ready', 'reviewed'];

/** Renders an image analysis and its suggested wording, which stays apart from the catalogue until it is reviewed. */
defineOptions({ name: 'SourceImageAnalysisPanel' });
const { t: ui } = useUiLocale();
const { editRefusal } = useRights();
const desk = useMarketingWorkspace();
const localError = ref<string | null>(null);
useErrorToast(localError);
const review = useSourceReview((message) => {
  // Cleared first, so the same refusal is reported again.
  localError.value = null;
  localError.value = message;
});
const { records, selected, text: reviewText, isDirty: dirty, isSaving: reviewBusy, hasConflict: conflicted } = review;
const selectedAssets = ref<string[]>([]);
const locale = ref<'uz' | 'ru' | 'en'>('uz');
const prompt = ref('');
const analyzedPrompt = ref('');
const analysisBusy = ref(false);
/** Names one request, so that a repeated one is never paid twice. */
const operationId = ref<string | null>(null);
const images = computed(
  () => desk.workspace.value?.assets.filter((item) => item.contentType.startsWith('image/')) ?? [],
);
const providerReady = computed(
  () => desk.workspace.value?.connections.find((item) => item.id === 'openai')?.status === 'configured',
);
const sourcesCurrent = computed(
  () =>
    selected.value?.sources.every((source) =>
      desk.workspace.value?.assets.some((asset) => asset.id === source.assetId && asset.sha256 === source.sha256),
    ) ?? false,
);
/** Whether the request instruction was typed and not yet sent. */
const promptDirty = computed(() => prompt.value.trim() !== '' && prompt.value !== analyzedPrompt.value);
const canReview = computed(
  () =>
    selected.value !== undefined &&
    ReviewableStatuses.includes(selected.value.status) &&
    reviewText.value.trim().length > 0 &&
    sourcesCurrent.value,
);
/** Why my wording cannot replace theirs, `null` while it can. */
const keepRefusal = computed(
  () => editRefusal.value ?? (canReview.value ? null : 'A text needs words and a source that is still current.'),
);
const canReuse = computed(
  () =>
    selected.value?.status === 'reviewed' &&
    selected.value.reviewedText !== null &&
    !dirty.value &&
    sourcesCurrent.value,
);
const page = usePageEdits(() => dirty.value || promptDirty.value || reviewBusy.value);
watch(
  () => JSON.stringify({ assets: selectedAssets.value, locale: locale.value, prompt: prompt.value }),
  () => {
    operationId.value = null;
  },
  { flush: 'sync' },
);
void review.load();

/** Opens another record, asking first when the editor holds unsaved wording. */
async function select(record: SourceAnalysisModel) {
  if (record.id === selected.value?.id) return;
  if (dirty.value && !(await page.confirmDiscard())) return;
  review.open(record);
}
/** Image selection is bounded to the broker's supported three sources. */
function toggle(id: string, value: boolean) {
  selectedAssets.value = value ? [...selectedAssets.value, id] : selectedAssets.value.filter((item) => item !== id);
}
/** The only action that can make a paid provider analysis request. */
async function analyze() {
  if (!providerReady.value || analysisBusy.value || selectedAssets.value.length < 1 || selectedAssets.value.length > 3)
    return;
  // Cleared first, so the same refusal is reported again.
  localError.value = null;
  if (prompt.value.length > MaximumPromptLength) {
    localError.value = 'The note must not exceed 2000 characters.';
    return;
  }
  const total = images.value
    .filter((item) => selectedAssets.value.includes(item.id))
    .reduce((sum, item) => sum + item.byteLength, 0);
  if (total > MaximumBytes) {
    localError.value = 'Selected images must total no more than 12 MiB.';
    return;
  }
  operationId.value ??= Guid.createV4();
  analysisBusy.value = true;
  let finished: SourceAnalysisModel | undefined;
  try {
    const sentPrompt = prompt.value;
    const result = await desk.analyzeSources({
      operationId: operationId.value,
      assetIds: [...selectedAssets.value],
      provider: 'openai',
      locale: locale.value,
      prompt: sentPrompt || undefined,
    });
    if (result.ok) {
      analyzedPrompt.value = sentPrompt;
      await review.load();
      finished = records.value.find((item) => item.id === result.value.id);
    }
  } finally {
    analysisBusy.value = false;
  }
  if (finished) await select(finished);
}
/** Reuse offers saved wording in the post editor without approving or saving a post. */
function reuse() {
  const record = selected.value;
  if (!record || !canReuse.value || !record.reviewedText) return;
  desk.reviewedCopy.value = { analysisId: record.id, revision: record.revision, text: record.reviewedText };
  desk.navigate('/posts/new');
}
</script>
<template>
  <div class="grid items-start gap-6 xl:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
    <section class="rounded-2xl border border-border bg-card p-5 sm:p-6">
      <div class="flex items-center gap-3">
        <Icon :icon="FileSearch" :size="20" class="text-primary" />
        <h2 class="font-editorial text-2xl">{{ ui('Post idea from an image') }}</h2>
      </div>
      <p class="mt-3 text-sm leading-7 text-muted-foreground">
        {{
          ui(
            'Choose 1–3 source images. Visible details and caption ideas are suggested. Images do not verify fabric composition, sizes or prices.',
          )
        }}
      </p>
      <fieldset :disabled="analysisBusy" class="mt-5 space-y-5">
        <legend class="sr-only">{{ ui('Image analysis request') }}</legend>
        <div class="grid max-h-80 grid-cols-2 gap-3 overflow-y-auto sm:grid-cols-3">
          <label
            v-for="asset in images"
            :key="asset.id"
            class="min-w-0 cursor-pointer rounded-xl border border-border p-3"
            ><img
              :src="AssetPictureExtensions.thumbnail(asset.url)"
              :alt="asset.fileName"
              loading="lazy"
              class="h-24 w-full bg-muted object-contain"
              @error="AssetPictureExtensions.showOriginal($event, asset.url)"
            /><span class="mt-2 flex items-start gap-2"
              ><CheckboxInput
                :model-value="selectedAssets.includes(asset.id)"
                :is-disabled="analysisBusy || (!selectedAssets.includes(asset.id) && selectedAssets.length >= 3)"
                @update:model-value="(value) => toggle(asset.id, value)"
              /><span class="break-all text-[10px] leading-5">{{ asset.fileName }}</span></span
            ></label
          >
        </div>
        <p v-if="!images.length" class="text-xs text-muted-foreground">
          {{ ui('Add the source image to the library first.') }}
        </p>
        <div>
          <label class="mb-2 block text-xs font-semibold">{{ ui('Language') }}</label
          ><SelectPicker
            v-model="locale"
            :options="[
              { itemKey: 'uz', value: 'uz', label: 'Uzbek' },
              { itemKey: 'ru', value: 'ru', label: 'Russian' },
              { itemKey: 'en', value: 'en', label: 'English' },
            ]"
            ><SelectPickerTrigger :aria-label="ui('Analysis language')"><SelectPickerValue /></SelectPickerTrigger
            ><SelectPickerContent
              ><SelectPickerItem item-key="uz" :label="ui('Uzbek')" /><SelectPickerItem
                item-key="ru"
                :label="ui('Russian')" /><SelectPickerItem item-key="en" :label="ui('English')" /></SelectPickerContent
          ></SelectPicker>
        </div>
        <div>
          <label for="analysis-prompt" class="mb-2 block text-xs font-semibold">{{ ui('What needs attention?') }}</label
          ><TextAreaInput
            id="analysis-prompt"
            v-model="prompt"
            :rows="3"
            :placeholder="ui('For example: turn colour and cut into a short post caption.')"
          />
        </div>
      </fieldset>
      <p class="mt-4 rounded-lg bg-muted p-3 text-xs leading-6 text-muted-foreground">
        {{
          providerReady
            ? ui('OpenAI · This button may start paid image analysis. Results are not accepted automatically.')
            : ui('OpenAI is not configured. Analysis is unavailable. Refreshing status reads saved settings only.')
        }}
      </p>
      <RightsButton
        needs="edit"
        class="mt-4"
        :is-disabled="
          !providerReady || selectedAssets.length < 1 || selectedAssets.length > 3 || desk.busy.value !== null
        "
        :is-loading="analysisBusy"
        @click="analyze"
        >{{ ui('Analyse images') }}</RightsButton
      >
      <Button
        variant="ghost"
        size="sm"
        class="mt-3"
        :is-disabled="analysisBusy || reviewBusy"
        @click="desk.refresh()"
        >{{ ui('Refresh service status') }}</Button
      >
      <p class="mt-3 text-[11px] leading-5 text-muted-foreground">
        {{
          ui(
            'Repeating an unchanged request does not create a new paid analysis. Changing the source or prompt starts a new request.',
          )
        }}
      </p>
    </section>
    <section class="rounded-2xl border border-border bg-card p-5 sm:p-6">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <h2 class="font-editorial text-2xl">{{ ui('Review suggestion') }}</h2>
        <Button
          size="sm"
          variant="ghost"
          :is-disabled="review.isLoading.value || analysisBusy || reviewBusy"
          @click="review.load"
          ><Icon :icon="RefreshCw" :size="14" class="mr-1" />{{ ui('Saved history') }}</Button
        >
      </div>

      <DataRegion
        class="mt-4"
        :is-first-load="review.isLoading.value && !review.hasRead.value"
        :has-data="review.hasRead.value"
        :error="review.hasFailed.value ? ui('Saved analyses could not be read.') : null"
        :is-empty="review.hasRead.value && !records.length"
        :empty-title="ui('No saved analysis yet')"
        :empty-description="ui('Start with the selected image.')"
        :unavailable-title="ui('Saved analyses are not available right now')"
        :loading-label="ui('Loading saved analyses…')"
        :retry-label="ui('Retry')"
        @retry="review.load"
      >
        <template #skeleton><SkeletonState class="h-32 w-full" /></template>
        <div class="flex max-h-40 flex-wrap gap-2 overflow-y-auto">
          <button
            v-for="record in records"
            :key="record.id"
            type="button"
            :aria-pressed="selected?.id === record.id"
            :disabled="reviewBusy"
            :class="[
              'min-h-11 rounded-lg border px-3 py-2 text-left text-[11px]',
              selected?.id === record.id ? 'border-primary bg-primary-soft' : 'border-border',
            ]"
            @click="select(record)"
          >
            {{ record.sources[0]?.fileName ?? ui('Analysis') }} ·
            {{ ui(MarketingExtensions.statusLabel(record.status)) }}
          </button>
        </div>
        <div v-if="selected" class="mt-5 space-y-4">
          <div class="flex flex-wrap items-center gap-3">
            <StatusIndicator :status="selected.status" />
            <p class="text-[11px] text-muted-foreground">
              {{ selected.provider }} · {{ selected.model ?? ui('Model unavailable') }} · {{ selected.revision
              }}{{ ui(' revision') }}
            </p>
          </div>
          <p v-if="selected.message" class="break-words text-xs leading-6 text-muted-foreground">
            {{ selected.message }}
          </p>
          <details class="rounded-lg bg-muted px-3 text-xs">
            <summary class="cursor-pointer py-3.5 font-semibold">
              {{ ui('Sources ·') }} {{ selected.sources.length }}
            </summary>
            <div v-for="source in selected.sources" :key="source.assetId" class="pb-3">
              <p class="break-all font-semibold">{{ source.fileName }}</p>
              <p class="mt-1 leading-6 text-muted-foreground">{{ source.provenance }}</p>
              <p class="break-all text-[10px] text-muted-foreground">SHA-256: {{ source.sha256 }}</p>
            </div>
          </details>
          <p v-if="!sourcesCurrent" class="text-xs leading-6 text-warning">
            {{ ui('The source has changed or the image is unavailable. This suggestion cannot be accepted now.') }}
          </p>
          <div v-if="selected.suggestedText">
            <h3 class="text-xs font-semibold">{{ ui('Original AI suggestion') }}</h3>
            <p class="mt-2 whitespace-pre-wrap break-words rounded-lg bg-muted p-4 text-sm leading-7">
              {{ selected.suggestedText }}
            </p>
          </div>
          <div v-if="['ready', 'reviewed'].includes(selected.status)">
            <label for="review-text" class="mb-2 block text-xs font-semibold">{{ ui('Your reviewed text') }}</label
            ><TextAreaInput id="review-text" v-model="reviewText" :rows="7" />
            <p class="mt-2 text-[11px] leading-6 text-muted-foreground">
              {{ ui('Check that it matches the product. This text does not change the catalogue.') }}
            </p>
            <SaveConflictAlert
              v-if="conflicted"
              class="mt-3"
              title="Someone else saved this text"
              description="Your text is kept above. Keep mine saves it over theirs. Take theirs drops it."
              :keep-refusal="keepRefusal"
              :is-busy="desk.busy.value !== null"
              @keep="review.keepMine"
              @take="review.takeTheirs"
            >
              <p class="mt-2 whitespace-pre-wrap break-words">{{ review.theirs.value }}</p>
            </SaveConflictAlert>
            <div class="mt-4 flex flex-wrap gap-3">
              <RightsButton
                needs="edit"
                :is-disabled="!canReview || conflicted || desk.busy.value !== null"
                :is-loading="reviewBusy"
                @click="review.save"
                >{{ ui('Save reviewed text') }}</RightsButton
              ><RightsButton needs="edit" variant="outline" :is-disabled="!canReuse || reviewBusy" @click="reuse"
                >{{ ui('Use in post') }} <Icon :icon="ArrowUpRight" :size="14" class="ml-1"
              /></RightsButton>
            </div>
            <p v-if="dirty" class="mt-3 text-xs text-warning">
              {{ ui('The text changed. Save the reviewed text before using it in a post.') }}
            </p>
          </div>
          <p
            v-if="selected.status === 'pending' || selected.status === 'unknown'"
            class="text-xs leading-6 text-warning"
          >
            {{ ui('This request has started. A paid request with an unknown outcome is not retried automatically.') }}
          </p>
        </div>
      </DataRegion>
    </section>
  </div>
</template>
