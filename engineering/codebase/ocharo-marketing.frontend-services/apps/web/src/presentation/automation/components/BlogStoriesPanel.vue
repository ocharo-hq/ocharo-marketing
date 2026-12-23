<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { BookOpen, RefreshCw } from 'lucide-vue-next';
import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { DataRegion } from '@wod-sdk-beta/fe/presentation/feedback';
import MarketingSelect from '@ocharomarketing/connect/MarketingSelect.vue';
import RightsButton from '@ocharomarketing/connect/RightsButton.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useBlogStories } from '../../../application/automation';
import { useMarketingWorkspace } from '../../../application/common';
import { ChannelType, SlotChannels, type BlogStoryModel } from '../../../domain/marketing';
import ChannelChecks from './ChannelChecks.vue';

/** Defines props for the posts that announce a Blog story. */
interface BlogStoriesPanelProps {
  /** The card a new draft starts from. */
  readonly presetId: string;
}

/** @internal How many stories the panel lists, latest first. */
const MaximumStories = 20;

/** Renders the published Blog stories and the draft each one can start. */
defineOptions({ name: 'BlogStoriesPanel' });
const props = defineProps<BlogStoriesPanelProps>();
const { t } = useUiLocale();
const desk = useMarketingWorkspace();
const { stories, isLoading, failure, load } = useBlogStories();
/** The product whose image the draft carries, `''` for the first one. */
const productId = ref('');
const channels = ref<ChannelType[]>([ChannelType.Telegram]);
const products = computed(() => desk.workspace.value?.products ?? []);
const productOptions = computed(() => [
  { value: '', label: t('Image: first product') },
  ...products.value.map((product) => ({
    value: product.id,
    label: t('Image: {name} · {id}', { name: product.name, id: product.id }),
  })),
]);
onMounted(load);

/** Creates the draft that announces one story; it is reviewed like any other. */
async function draft(story: BlogStoryModel) {
  const image = productId.value || products.value[0]?.id;
  if (!image) return;
  const result = await desk.draftFromStory({
    link: story.link,
    productId: image,
    channels: channels.value,
    locale: 'uz',
    presetId: props.presetId,
  });
  if (!result.ok) return;
  desk.notice.value = 'A draft for the Blog story was created.';
  await load();
}
</script>

<template>
  <section class="rounded-2xl border border-border bg-card p-6" aria-labelledby="blog-heading">
    <div class="flex flex-wrap items-start justify-between gap-4">
      <div class="min-w-0 flex-1 basis-60">
        <h2 id="blog-heading" class="flex items-center gap-2 font-editorial text-2xl">
          <Icon :icon="BookOpen" :size="18" />{{ t('Blog stories') }}
        </h2>
        <p class="mt-1 text-sm text-muted-foreground">
          {{ t('A post draft announcing a published Ocharo Blog story.') }}
        </p>
      </div>
      <Button
        variant="ghost"
        class="min-h-11 min-w-11"
        :aria-label="t('Refresh Blog stories')"
        :is-disabled="isLoading"
        :is-loading="isLoading"
        @click="load"
        ><Icon :icon="RefreshCw" :size="16"
      /></Button>
    </div>
    <div class="mt-3 flex flex-wrap items-end gap-x-6 gap-y-3">
      <MarketingSelect
        v-model="productId"
        class="min-h-11 w-full sm:w-72"
        :label="t('Product for image')"
        :options="productOptions"
        :disabled="desk.busy.value !== null"
      />
      <ChannelChecks v-model="channels" :channels="SlotChannels" />
    </div>
    <DataRegion
      class="mt-4"
      :is-first-load="isLoading && stories === null"
      :is-refreshing="isLoading && stories !== null"
      :error="failure === null ? null : { message: failure }"
      :has-data="stories !== null"
      :is-empty="stories?.length === 0"
      :empty-title="t('No published Blog stories yet.')"
      :unavailable-title="t('Blog stories are unavailable right now.')"
      :loading-label="t('Loading Blog stories…')"
      @retry="load"
    >
      <template #retry="{ retry }">
        <Button variant="outline" class="min-h-11" @click="retry">{{ t('Retry') }}</Button>
      </template>
      <template #skeleton>
        <div class="space-y-3" aria-hidden="true">
          <div v-for="row in 3" :key="row" class="h-14 animate-pulse rounded-lg bg-muted" />
        </div>
      </template>
      <ul class="divide-y divide-border">
        <li
          v-for="story in stories?.slice(0, MaximumStories)"
          :key="story.link"
          class="flex flex-wrap items-center justify-between gap-3 py-3"
        >
          <div class="min-w-0 flex-1 basis-60">
            <a
              :href="story.link"
              target="_blank"
              rel="noopener"
              class="inline-block py-2 font-editorial text-lg hover:text-primary lg:py-0"
              >{{ story.title }}</a
            >
            <p class="truncate text-xs text-muted-foreground">
              {{ [story.topic, story.excerpt].filter(Boolean).join(' · ') }}
            </p>
          </div>
          <span
            v-if="story.draftId"
            class="rounded-full bg-success-soft px-3 py-1 text-xs text-success-soft-foreground"
            >{{ t('Draft exists') }}</span
          >
          <RightsButton
            v-else
            needs="edit"
            class="min-h-11"
            :is-disabled="channels.length === 0 || desk.busy.value !== null || !products.length"
            @click="draft(story)"
            >{{ t('Post draft') }}</RightsButton
          >
        </li>
      </ul>
    </DataRegion>
  </section>
</template>
