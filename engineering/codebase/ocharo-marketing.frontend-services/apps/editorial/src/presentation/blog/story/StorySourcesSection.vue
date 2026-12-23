<script setup lang="ts">
import { Plus, Trash2 } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { ArticleInput } from '../../../domain/blog/BlogModels';

/** Renders the sources a story's sections cite by number. */
defineOptions({ name: 'StorySourcesSection' });
const draft = defineModel<ArticleInput>('draft', { required: true });
const { t: ui } = useUiLocale();

/** Removes a source and renumbers the citations after it. */
function removeSource(index: number): void {
  draft.value.sources.splice(index, 1);
  for (const section of draft.value.sections)
    section.sourceIndexes = (section.sourceIndexes ?? [])
      .filter((i) => i !== index)
      .map((i) => (i > index ? i - 1 : i));
}
</script>

<template>
  <section class="panel" aria-labelledby="sources">
    <div class="flex items-center justify-between">
      <h2 id="sources" class="font-editorial text-2xl">{{ ui('Sources') }}</h2>
      <button
        type="button"
        class="btn-outline"
        @click="draft.sources.push({ label: '', url: 'https://', supports: null })"
      >
        <Icon :icon="Plus" :size="14" />{{ ui('Source') }}
      </button>
    </div>
    <ul class="mt-4 space-y-3">
      <li
        v-for="(source, index) in draft.sources"
        :key="index"
        class="grid gap-2 rounded-xl border border-border p-3 sm:grid-cols-[1fr_1fr_auto]"
      >
        <input v-model="source.label" class="field" :placeholder="ui('Name')" :aria-label="ui('Source name')" />
        <input
          v-model="source.url"
          class="field font-mono text-xs"
          placeholder="https://"
          :aria-label="ui('Source URL')"
        />
        <Button
          size="sm"
          variant="ghost"
          tone="danger"
          shape="square"
          class="pointer-coarse:size-11"
          :aria-label="ui('Remove source')"
          @click="removeSource(index)"
          ><Icon :icon="Trash2" :size="14"
        /></Button>
        <input
          v-model="source.supports"
          class="field sm:col-span-3"
          :placeholder="ui('Supporting which claim (optional)')"
          :aria-label="ui('Note')"
        />
      </li>
    </ul>
  </section>
</template>
