<script setup lang="ts">
import { computed } from 'vue';
import { RouterLink } from 'vue-router';

import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import type { ArticleDetail, StoryOption } from '../../../domain/blog/BlogModels';
import { hasPublicPage, languageLabels } from '../../../domain/blog/BlogRules';
import ReadFailureNote from '../components/ReadFailureNote.vue';

/** Defines props for a story's editions in other languages. */
interface StoryEditionsPanelProps {
  readonly detail: ArticleDetail;
  readonly stories: readonly StoryOption[];
  /** Whether the other stories could not be read, so an edition may be missing from the list. */
  readonly hasFailed: boolean;
  /** Why no edition can be created now; `null` when one can. */
  readonly refusal: string | null;
}

/** Renders a story's language editions and the ones that can still be created. */
defineOptions({ name: 'StoryEditionsPanel' });
const props = defineProps<StoryEditionsPanelProps>();
const emit = defineEmits<{ create: [language: string]; retry: [] }>();
const { t: ui } = useUiLocale();
const story = computed(() => props.detail.document);
const groupKey = computed(() => story.value.translationKey ?? story.value.slug);
const editions = computed(() =>
  props.stories.filter(
    (other) =>
      other.id !== props.detail.id &&
      (other.translationKey ?? other.slug) === groupKey.value &&
      other.status !== 'archived',
  ),
);
/** The languages without an edition that the publication has pages in. */
const missingLanguages = computed(() =>
  Object.keys(languageLabels).filter(
    (language) =>
      language !== story.value.language &&
      hasPublicPage(story.value.publication, language) &&
      !editions.value.some((edition) => edition.language === language),
  ),
);
</script>

<template>
  <section class="panel" aria-labelledby="editions">
    <h2 id="editions" class="font-editorial text-2xl">{{ ui('Languages') }}</h2>
    <p class="mt-1 text-xs text-muted-foreground">
      {{ ui('This story:') }} {{ languageLabels[story.language]
      }}{{
        (story.publication ?? 'blog') === 'blog'
          ? ui('. Editions link to each other with hreflang; Uzbek uses /uz/ and Russian /ru/.')
          : ui('. Atlas and Wear have English pages only, so there are no editions to create.')
      }}
    </p>
    <ul v-if="editions.length" class="mt-3 space-y-1 text-sm">
      <li v-for="edition in editions" :key="edition.id">
        <RouterLink :to="`/stories/${edition.id}`" class="text-primary underline"
          >{{ languageLabels[edition.language] }}: {{ edition.title }}</RouterLink
        >
        <span class="ml-1 text-xs text-muted-foreground">({{ ui(edition.status) }})</span>
      </li>
    </ul>
    <ReadFailureNote
      v-if="props.hasFailed"
      class="mt-3"
      message="The editions could not load."
      @retry="emit('retry')"
    />
    <div v-else-if="missingLanguages.length" class="mt-3 flex flex-wrap gap-2">
      <Button
        v-for="language in missingLanguages"
        :key="language"
        variant="outline"
        :is-unavailable="props.refusal !== null"
        :unavailable-label="ui(props.refusal)"
        @click="emit('create', language)"
        >{{ languageLabels[language] }} {{ ui('create edition') }}</Button
      >
    </div>
  </section>
</template>
