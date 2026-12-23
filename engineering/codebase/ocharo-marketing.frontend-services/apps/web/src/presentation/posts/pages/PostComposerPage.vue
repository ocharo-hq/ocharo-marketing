<script setup lang="ts">
import { ArrowLeft } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { SkeletonState } from '@wod-sdk-beta/fe/presentation/feedback';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useMarketingWorkspace } from '../../../application/common';
import { StoredPostState, useStoredPost } from '../../../application/posts';
import PostEditor from '../components/PostEditor.vue';

/** Defines what the address of the composer names. */
interface PostComposerPageProps {
  /** The stored post; absent for a new one. */
  readonly draftId?: string;
  /** The product a new post starts with. */
  readonly productId?: string;
  /** The template a new post starts with. */
  readonly presetId?: string;
}

/** Renders the editor of the post an address names, or says why there is none. */
defineOptions({ name: 'PostComposerPage' });
const props = defineProps<PostComposerPageProps>();
const { t } = useUiLocale();
const desk = useMarketingWorkspace();
const { post, state, load } = useStoredPost(props.draftId);
</script>

<template>
  <PostEditor
    v-if="state === StoredPostState.Ready"
    :post="post"
    :product-id="props.productId"
    :preset-id="props.presetId"
  />
  <div v-else class="space-y-6">
    <button
      type="button"
      class="inline-flex min-h-11 items-center gap-2 text-xs text-muted-foreground lg:min-h-8"
      @click="desk.navigate('/posts')"
    >
      <Icon :icon="ArrowLeft" :size="14" />{{ t('Back to posts') }}
    </button>
    <template v-if="state === StoredPostState.Loading">
      <h1 class="font-editorial text-3xl">{{ t('Edit post') }}</h1>
      <div class="grid gap-5 xl:grid-cols-[250px_minmax(280px,1fr)_330px]" aria-busy="true">
        <span role="status" class="sr-only">{{ t('Loading the post…') }}</span>
        <SkeletonState v-for="column in 3" :key="column" class="h-96 w-full" />
      </div>
    </template>
    <div v-else-if="state === StoredPostState.Missing" class="rounded-xl border border-border bg-card p-6">
      <h1 class="font-editorial text-2xl">{{ t('Post not found') }}</h1>
      <p class="mt-2 text-sm text-muted-foreground">
        {{ t('It was deleted, or the address is wrong. Open another post from the list.') }}
      </p>
    </div>
    <div v-else class="rounded-xl border border-border bg-card p-6">
      <h1 class="font-editorial text-2xl">{{ t('This post is not available right now') }}</h1>
      <p class="mt-2 text-sm text-muted-foreground">{{ t('Nothing was changed. Try again in a moment.') }}</p>
      <Button class="mt-4 min-h-11 lg:min-h-0" variant="outline" @click="load">{{ t('Retry') }}</Button>
    </div>
  </div>
</template>
