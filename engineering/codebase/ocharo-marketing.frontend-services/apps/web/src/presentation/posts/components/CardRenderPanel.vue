<script setup lang="ts">
import { computed } from 'vue';
import { Sparkles } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import { useCardRenderer, type CardRender, type PostEditor } from '../../../application/posts';
import CardPreview from '../../common/CardPreview.vue';
import StatusIndicator from '../../common/StatusIndicator.vue';

/** Defines props for the preview of a post's card and its rendering. */
interface CardRenderPanelProps {
  readonly editor: PostEditor;
  readonly render: CardRender;
}

/** Renders the card as it stands now and the job that turns it into an image. */
defineOptions({ name: 'CardRenderPanel' });
const props = defineProps<CardRenderPanelProps>();
const { t } = useUiLocale();
const desk = useMarketingWorkspace();
const { form } = props.editor;
const { composition, job, canUse, render, use } = props.render;
const { reason: rendererReason } = useCardRenderer();
const preset = computed(() => desk.workspace.value?.presets.find((item) => item.id === form.presetId));
/** What the card still needs before it can be rendered, `null` when nothing. */
const missing = computed(() => {
  if (!form.title.trim()) return 'Enter a title to prepare the image.';
  return preset.value?.requiresFabric && !form.fabricAssetId ? 'Choose a fabric photo to prepare the image.' : null;
});
</script>

<template>
  <section class="rounded-2xl border border-border bg-muted p-5">
    <div class="mb-4 flex items-center justify-between">
      <h2 class="text-xs font-semibold">{{ t('Post preview') }}</h2>
      <span class="text-xs text-muted-foreground">1080 × 1350</span>
    </div>
    <div class="mx-auto max-w-90"><CardPreview :composition="composition" /></div>
    <div class="mt-5 flex flex-col items-center gap-2 text-center">
      <RightsButton
        needs="edit"
        class="min-h-11 lg:min-h-0"
        :is-loading="desk.busy.value === 'render'"
        :is-disabled="desk.busy.value !== null || missing !== null || rendererReason !== null"
        @click="render"
        ><Icon :icon="Sparkles" :size="16" class="mr-2" />{{ t('Prepare image') }}</RightsButton
      >
      <p v-if="rendererReason ?? missing" role="status" class="max-w-90 text-xs leading-5 text-muted-foreground">
        {{ t(rendererReason ?? missing) }}
      </p>
    </div>
    <div v-if="job" class="mt-4 rounded-xl bg-card p-4" aria-live="polite">
      <div class="flex items-center justify-between gap-3">
        <StatusIndicator :status="job.status" /><Button
          v-if="canUse"
          size="sm"
          variant="outline"
          class="min-h-11 lg:min-h-0"
          @click="use"
          >{{ t('Add to post') }}</Button
        >
      </div>
      <p
        v-if="job.message"
        :class="[
          'mt-2 break-words text-xs leading-5',
          job.status === 'failed' ? 'text-destructive' : 'text-muted-foreground',
        ]"
      >
        {{ t(job.message) }}
      </p>
      <p v-if="job.status === 'completed' && !canUse" class="mt-2 text-xs text-warning">
        {{ t('Regenerate the image if the appearance changed.') }}
      </p>
    </div>
  </section>
</template>
