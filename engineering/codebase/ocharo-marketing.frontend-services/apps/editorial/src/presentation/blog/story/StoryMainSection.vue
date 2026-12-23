<script setup lang="ts">
import { computed } from 'vue';

import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useBlogStore } from '../../../application/blog';
import type { ArticleInput } from '../../../domain/blog/BlogModels';
import ReadFailureNote from '../components/ReadFailureNote.vue';

/** Renders a story's title, address, topic, language and opening text. */
defineOptions({ name: 'StoryMainSection' });
const draft = defineModel<ArticleInput>('draft', { required: true });
const props = defineProps<{
  readonly isLocked: boolean;
  /** Whether the story is on the site now, where a new address has consequences. */
  readonly isLive: boolean;
}>();
const emit = defineEmits<{ titleInput: []; slugInput: [] }>();
const { t: ui } = useUiLocale();
const store = useBlogStore();
/** The topics, with the story's own when it was made after they were read. */
const topicOptions = computed(() => {
  const options = store.topics.value.map((topic) => ({ value: topic.key, label: topic.short }));
  const { topic } = draft.value;
  return !topic || options.some(({ value }) => value === topic)
    ? options
    : [...options, { value: topic, label: topic }];
});
</script>

<template>
  <section class="panel" aria-labelledby="basics">
    <h2 id="basics" class="font-editorial text-2xl">{{ ui('Main') }}</h2>
    <div class="mt-4 grid gap-4">
      <div>
        <label class="label" for="title">{{ ui('Title') }}</label>
        <input id="title" v-model="draft.title" class="field text-base" @input="emit('titleInput')" />
      </div>
      <div class="grid gap-4 sm:grid-cols-3">
        <div class="sm:col-span-2">
          <label class="label" for="slug">{{ ui('URL (/journal/…/)') }}</label>
          <input
            id="slug"
            v-model="draft.slug"
            class="field font-mono text-xs"
            :aria-describedby="props.isLive ? 'slug-rename' : undefined"
            @input="emit('slugInput')"
          />
          <p v-if="props.isLive" id="slug-rename" class="mt-1 text-xs text-muted-foreground">
            {{
              ui(
                'This story is live. If you change its address, the old one redirects to it, and the links in other stories follow.',
              )
            }}
          </p>
        </div>
        <div>
          <label class="label" for="topic">{{ ui('Topic') }}</label>
          <MarketingSelect
            id="topic"
            v-model="draft.topic"
            :label="ui('Topic')"
            :options="topicOptions"
            :disabled="props.isLocked"
          />
          <ReadFailureNote
            v-if="store.topicsFailed.value"
            class="mt-1"
            message="The topics could not load."
            @retry="store.loadTopics()"
          />
        </div>
      </div>
      <div class="grid gap-4 sm:grid-cols-3">
        <div>
          <label class="label" for="format">{{ ui('Format') }}</label
          ><input id="format" v-model="draft.format" class="field" :placeholder="ui('Wardrobe puzzle')" />
        </div>
        <div>
          <label class="label" for="prompt">{{ ui('Card phrase') }}</label
          ><input id="prompt" v-model="draft.cardPrompt" class="field" :placeholder="ui('Borrow the idea.')" />
        </div>
        <div>
          <label class="label" for="lang">{{ ui('Language') }}</label>
          <MarketingSelect
            id="lang"
            v-model="draft.language"
            :label="ui('Language')"
            :options="[
              { value: 'en' as const, label: ui('English') },
              { value: 'uz' as const, label: 'O‘zbekcha' },
              { value: 'ru' as const, label: 'Русский' },
            ]"
            :disabled="props.isLocked"
          />
        </div>
      </div>
      <div>
        <label class="label" for="excerpt">{{ ui('Short description (card and feed)') }}</label
        ><textarea id="excerpt" v-model="draft.excerpt" rows="2" class="field"></textarea>
      </div>
      <div>
        <label class="label" for="intro">{{ ui('Introduction') }}</label
        ><textarea id="intro" v-model="draft.intro" rows="4" class="field"></textarea>
      </div>
      <div>
        <label class="label" for="promise">{{ ui('Reader promise (internal, not published)') }}</label
        ><input id="promise" v-model="draft.readerPromise" class="field" />
      </div>
    </div>
  </section>
</template>
