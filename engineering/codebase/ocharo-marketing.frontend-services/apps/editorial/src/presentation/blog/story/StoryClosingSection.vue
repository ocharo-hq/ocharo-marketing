<script setup lang="ts">
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { ArticleInput } from '../../../domain/blog/BlogModels';

/** Renders what a story leaves its reader with. */
defineOptions({ name: 'StoryClosingSection' });
const draft = defineModel<ArticleInput>('draft', { required: true });
const { t: ui } = useUiLocale();
</script>

<template>
  <section class="panel" aria-labelledby="closing">
    <h2 id="closing" class="font-editorial text-2xl">{{ ui('Conclusion') }}</h2>
    <div class="mt-4 grid gap-4">
      <div>
        <label class="label" for="takeaway">{{ ui('“Take this with you”') }}</label
        ><textarea id="takeaway" v-model="draft.takeaway" rows="2" class="field"></textarea>
      </div>
      <div>
        <label class="label" for="question">{{ ui('Closing question') }}</label
        ><input id="question" v-model="draft.closingQuestion" class="field" />
      </div>
    </div>
  </section>
</template>
