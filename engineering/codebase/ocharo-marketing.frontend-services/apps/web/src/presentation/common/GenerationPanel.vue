<script setup lang="ts">
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';
import SelectPickerTrigger from './PickerTrigger.vue';
import { computed, nextTick, ref, useTemplateRef } from 'vue';
import { Sparkles } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button, LoadMoreButton } from '@wod-sdk-beta/fe/presentation/actions';
import {
  SelectPicker,
  SelectPickerContent,
  SelectPickerItem,
  SelectPickerValue,
  TextAreaInput,
  TextInput,
} from '@wod-sdk-beta/fe/presentation/forms';

import { useMarketingWorkspace, usePageEdits } from '../../application/common';
import { AssetPictureExtensions, useShownItems } from '../../application/products';
import type { GenerationJobModel } from '../../domain/marketing';
import StatusIndicator from './StatusIndicator.vue';
const { t: ui, formatDate } = useUiLocale();

/** Requests actual provider image jobs with explicitly selected product references. */
defineOptions({ name: 'GenerationPanel' });
const desk = useMarketingWorkspace();
const workspace = desk.workspace;
const provider = ref('openai');
const productId = ref(workspace.value?.products[0]?.id ?? '');
const prompt = ref('');
const sentPrompt = ref('');
const model = ref('');
const referenceAssetIds = ref<string[]>([]);
const promptField = useTemplateRef<InstanceType<typeof TextAreaInput>>('promptField');
const historyList = useTemplateRef<HTMLElement>('historyList');
/** The selected source product determines available reference imagery. */
const product = computed(() => workspace.value?.products.find((item) => item.id === productId.value));
/** References are existing assets, never inferred external photographs. */
const references = computed(
  () => workspace.value?.assets.filter((item) => product.value?.assetIds.includes(item.id)) ?? [],
);
/** The connection describes configuration without claiming provider verification. */
const connection = computed(() => workspace.value?.connections.find((item) => item.id === provider.value));
/** The history contains only persisted non-card generation jobs. */
const history = computed(() =>
  [...(workspace.value?.generationJobs ?? [])]
    .filter((item) => item.kind !== 'card')
    .sort((a, b) => b.createdAt.localeCompare(a.createdAt)),
);
/** Whether a prompt was typed and not yet sent. */
const promptDirty = computed(() => prompt.value.trim() !== '' && prompt.value !== sentPrompt.value);
const page = usePageEdits(() => promptDirty.value);
const { loader: historyLoader, shown: shownHistory } = useShownItems<GenerationJobModel>({
  items: () => history.value,
  key: (job) => job.id,
  list: historyList,
});

/** Resolves the addresses of a job's outputs the library holds. */
function outputs(job: GenerationJobModel): string[] {
  return job.outputAssetIds.flatMap((id) => workspace.value?.assets.find((asset) => asset.id === id)?.url ?? []);
}

/** Toggles an explicit existing reference for the provider request. */
function toggleReference(id: string) {
  referenceAssetIds.value = referenceAssetIds.value.includes(id)
    ? referenceAssetIds.value.filter((item) => item !== id)
    : [...referenceAssetIds.value, id];
}

/** Selects the recorded front asset as the generation reference. */
function useFront() {
  referenceAssetIds.value = product.value ? [product.value.heroAssetId] : [];
}

/** Submits a configured provider request without fabricating unavailable results. */
async function generate() {
  if (!prompt.value.trim()) {
    desk.error.value = 'Write an image prompt.';
    return;
  }
  const submitted = prompt.value;
  const validReferences = referenceAssetIds.value.filter((id) => references.value.some((asset) => asset.id === id));
  const result = await desk.generate({
    provider: provider.value,
    prompt: submitted,
    productId: productId.value || undefined,
    referenceAssetIds: validReferences,
    model: model.value.trim() || undefined,
  });
  if (result.ok) {
    sentPrompt.value = submitted;
    desk.notice.value = 'Image request queued.';
  }
}

/** Puts a failed request back in the form with its source images and model; nothing is sent here. */
async function retry(job: GenerationJobModel) {
  if (promptDirty.value && prompt.value !== job.prompt && !(await page.confirmDiscard())) return;
  provider.value = job.provider;
  productId.value = job.productId ?? '';
  prompt.value = job.prompt;
  sentPrompt.value = job.prompt;
  referenceAssetIds.value = [...(job.referenceAssetIds ?? [])];
  model.value = job.model ?? '';
  desk.notice.value = 'Request restored. Check the source images, then generate.';
  await nextTick();
  promptField.value?.el?.focus();
}
</script>

<template>
  <section class="grid items-start gap-6 lg:grid-cols-[1.1fr_1fr]">
    <div class="space-y-5 rounded-2xl border border-border bg-card p-6">
      <div class="flex items-center gap-3">
        <span class="rounded-xl bg-primary-soft p-3 text-primary"><Icon :icon="Sparkles" :size="21" /></span>
        <div>
          <h2 class="font-editorial text-2xl">{{ ui('New image') }}</h2>
          <p class="mt-1 text-xs text-muted-foreground">
            {{ ui('A new look or background suggestion for an existing product.') }}
          </p>
        </div>
      </div>
      <div class="grid gap-4 sm:grid-cols-2">
        <div>
          <label class="mb-2 block text-xs font-semibold">{{ ui('Service') }}</label
          ><SelectPicker
            v-model="provider"
            :options="[
              { itemKey: 'openai', value: 'openai', label: 'OpenAI' },
              { itemKey: 'gemini', value: 'gemini', label: 'Gemini' },
            ]"
            ><SelectPickerTrigger :aria-label="ui('Image generation service')"
              ><SelectPickerValue /></SelectPickerTrigger
            ><SelectPickerContent
              ><SelectPickerItem item-key="openai" label="OpenAI" /><SelectPickerItem
                item-key="gemini"
                label="Gemini" /></SelectPickerContent
          ></SelectPicker>
        </div>
        <div>
          <label class="mb-2 block text-xs font-semibold">{{ ui('Product') }}</label
          ><SelectPicker
            v-model="productId"
            :options="workspace?.products.map((item) => ({ itemKey: item.id, value: item.id, label: item.name }))"
            ><SelectPickerTrigger :aria-label="ui('Product for image generation')"
              ><SelectPickerValue /></SelectPickerTrigger
            ><SelectPickerContent
              ><SelectPickerItem
                v-for="item in workspace?.products"
                :key="item.id"
                :item-key="item.id"
                :label="item.name" /></SelectPickerContent
          ></SelectPicker>
        </div>
      </div>
      <div v-if="connection" class="rounded-xl bg-muted p-4">
        <div class="flex items-center gap-2">
          <StatusIndicator :status="connection.status" /><span class="text-xs font-semibold">{{
            connection.name
          }}</span>
        </div>
        <p class="mt-2 text-xs leading-6 text-muted-foreground">{{ ui(connection.setupHint) }}</p>
      </div>
      <div>
        <div class="mb-3 flex items-center justify-between">
          <label class="text-xs font-semibold">{{ ui('Source image') }}</label
          ><button type="button" class="min-h-11 text-xs font-semibold text-primary" @click="useFront">
            {{ ui('Choose front view') }}
          </button>
        </div>
        <div class="grid grid-cols-3 gap-3">
          <button
            v-for="asset in references"
            :key="asset.id"
            type="button"
            :class="[
              'relative flex aspect-square items-center justify-center rounded-xl border bg-muted p-3',
              referenceAssetIds.includes(asset.id) ? 'border-primary ring-1 ring-primary' : 'border-border',
            ]"
            :aria-pressed="referenceAssetIds.includes(asset.id)"
            @click="toggleReference(asset.id)"
          >
            <img
              :src="AssetPictureExtensions.thumbnail(asset.url)"
              :alt="asset.fileName"
              loading="lazy"
              class="h-full w-full object-contain"
              @error="AssetPictureExtensions.showOriginal($event, asset.url)"
            /><span
              v-if="referenceAssetIds.includes(asset.id)"
              class="absolute right-2 top-2 size-3 rounded-full bg-primary"
            />
          </button>
        </div>
        <p class="mt-2 text-xs text-muted-foreground">
          {{ ui('Selected images will be sent to the service with the request.') }}
        </p>
      </div>
      <label class="block text-xs font-semibold"
        >{{ ui('Prompt')
        }}<TextAreaInput
          ref="promptField"
          v-model="prompt"
          class="mt-2"
          :rows="5"
          :aria-label="ui('Image prompt')"
          :placeholder="ui('For example: show the unchanged product against a quiet studio background…')"
      /></label>
      <details>
        <summary class="cursor-pointer py-3.5 text-xs text-muted-foreground">{{ ui('Model setting') }}</summary>
        <TextInput
          v-model="model"
          :aria-label="ui('Image generation model')"
          :placeholder="ui('Service model name · optional')"
        />
      </details>
      <RightsButton
        needs="edit"
        :is-loading="desk.busy.value === 'generate'"
        :is-disabled="!prompt.trim() || desk.busy.value !== null"
        @click="generate"
        ><Icon :icon="Sparkles" :size="16" class="mr-2" />{{ ui('Generate image') }}</RightsButton
      >
      <p class="text-xs leading-6 text-muted-foreground">
        {{
          ui('Review the generated image against the product’s shape and fabric. The prepared caption stays separate.')
        }}
      </p>
    </div>
    <div class="space-y-4">
      <h2 class="font-editorial text-xl">{{ ui('Results history') }}</h2>
      <div
        v-if="!history.length"
        class="flex min-h-64 flex-col items-center justify-center rounded-2xl border border-dashed border-border bg-card p-6 text-center"
      >
        <Icon :icon="Sparkles" :size="28" class="mb-4 text-muted-foreground" />
        <h3 class="text-sm font-semibold">{{ ui('No generated images yet') }}</h3>
        <p class="mt-2 max-w-xs text-xs leading-6 text-muted-foreground">
          {{ ui('Configure the service and submit a prompt with a clear source.') }}
        </p>
      </div>
      <div ref="historyList" class="space-y-4">
        <article
          v-for="(job, index) in shownHistory"
          :key="job.id"
          v-bind="historyLoader.itemAttrs(index)"
          class="rounded-2xl border border-border bg-card p-5"
        >
          <div class="flex items-center justify-between">
            <span class="text-xs font-semibold">{{ job.provider }}</span
            ><StatusIndicator :status="job.status" />
          </div>
          <p class="mt-3 line-clamp-3 text-xs leading-6 text-muted-foreground">{{ job.prompt }}</p>
          <p v-if="job.message" class="mt-2 break-words text-xs leading-5 text-warning">{{ job.message }}</p>
          <Button v-if="job.status === 'failed'" size="sm" variant="outline" class="mt-3" @click="retry(job)">{{
            ui('Retry')
          }}</Button>
          <div v-if="outputs(job).length" class="mt-4 grid grid-cols-2 gap-2">
            <a
              v-for="url in outputs(job)"
              :key="url"
              :href="url"
              target="_blank"
              rel="noopener noreferrer"
              class="rounded-xl bg-muted p-2"
              ><img
                :src="AssetPictureExtensions.thumbnail(url)"
                :alt="ui('Generated image')"
                loading="lazy"
                class="aspect-square w-full object-contain"
                @error="AssetPictureExtensions.showOriginal($event, url)"
            /></a>
          </div>
          <p class="mt-3 text-xs text-muted-foreground">{{ formatDate(job.createdAt) }}</p>
        </article>
      </div>
      <LoadMoreButton :loader="historyLoader" />
    </div>
  </section>
</template>
