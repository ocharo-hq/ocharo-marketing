<script setup lang="ts">
import { computed, nextTick, onMounted, ref, useTemplateRef } from 'vue';
import { RouterLink, useRoute, useRouter } from 'vue-router';
import { ArrowLeft } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import { Button } from '@wod-sdk-beta/fe/presentation/actions';
import { useRefresh } from '@wod-sdk-beta/fe/query';
import ConfirmModal from '@ocharomarketing/connect/ConfirmModal.vue';
import { TashkentExtensions } from '@ocharomarketing/connect/TashkentExtensions';
import UnsavedChangesGuard from '@ocharomarketing/connect/UnsavedChangesGuard.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useArticleEditor, useBlogStore } from '../../application/blog';
import type { ArticleStatus } from '../../domain/blog/BlogModels';
import { publicationPath } from '../../domain/blog/BlogRules';
import EditorSkeleton from './components/EditorSkeleton.vue';
import StatusBadge from './components/StatusBadge.vue';
import StoryClosingSection from './story/StoryClosingSection.vue';
import StoryEditionsPanel from './story/StoryEditionsPanel.vue';
import StoryHistoryPanel from './story/StoryHistoryPanel.vue';
import StoryLinksSection from './story/StoryLinksSection.vue';
import StoryMainSection from './story/StoryMainSection.vue';
import StoryPublicationSection from './story/StoryPublicationSection.vue';
import StoryPublishingPanel from './story/StoryPublishingPanel.vue';
import StorySaveBar from './story/StorySaveBar.vue';
import StorySourcesSection from './story/StorySourcesSection.vue';
import StoryTextSection from './story/StoryTextSection.vue';

/** Structured story editor with live server preview and publishing controls. */
defineOptions({ name: 'StoryEditorPage' });
const { t: ui, formatWhen } = useUiLocale();
const route = useRoute();
const router = useRouter();
const store = useBlogStore();
const editor = useArticleEditor();
const { draft, detail, conflict, dirty, busy, loading, canEdit, editRefusal, approvalRefusal } = editor;
const { blockers, refusals, stats } = editor;
const question = useTemplateRef<InstanceType<typeof ConfirmModal>>('question');
const links = useTemplateRef<InstanceType<typeof StoryLinksSection>>('links');
const loaded = ref(false);
const imageBusy = ref(false);
const pendingImageEdits = ref(false);
/** Whether a tag field holds text that is not a tag yet. */
const pendingText = ref(false);
const note = ref('');
const id = computed(() => (typeof route.params.id === 'string' ? route.params.id : null));
const { refresh, refreshing } = useRefresh(async () => {
  if (id.value) await Promise.all([editor.load(id.value), store.loadTopics()]);
});
const hasUnsavedEdits = computed(() => dirty.value || pendingText.value || pendingImageEdits.value || imageBusy.value);
/** Whether a write or a read holds the fields. */
const isHeld = computed(() => busy.value || loading.value || refreshing.value);
const isLocked = computed(() => isHeld.value || !canEdit.value);
const status = computed(() => detail.value?.document.status ?? 'draft');
/** The stored title, which the questions name the story by. */
const title = computed(() => detail.value?.document.title ?? '');
const previewUrl = computed(() =>
  detail.value ? `${store.links.preview(detail.value.id)}?v=${editor.previewNonce.value}` : null,
);
/** Why the signed-in person cannot change a story readers see, or are about to; `null` for any other story. */
function readerRefusal(of: ArticleStatus | undefined) {
  return editRefusal.value ?? (of === 'published' || of === 'scheduled' ? approvalRefusal.value : null);
}
/** Why the picture on screen cannot be saved yet. */
const imageRefusal = computed(() =>
  pendingImageEdits.value || imageBusy.value ? 'Apply or cancel image edits before saving.' : null,
);
const keepRefusal = computed(() => readerRefusal(conflict.value?.document.status) ?? imageRefusal.value);
/** Why no edition can be created now; `null` when one can. */
const editionRefusal = computed(() => {
  if (editRefusal.value) return editRefusal.value;
  if (isHeld.value) return 'Wait for the last action to finish.';
  return hasUnsavedEdits.value ? 'Save or cancel your changes first.' : null;
});
/** Why no revision can be restored now; `null` when one can. */
const restoreRefusal = computed(() => {
  if (approvalRefusal.value) return approvalRefusal.value;
  if (isHeld.value) return 'Wait for the last action to finish.';
  return hasUnsavedEdits.value ? 'Save or cancel your changes first.' : null;
});
/** Why Save does nothing now, the nearest reason first; `null` when it saves. */
const saveRefusal = computed(() => {
  const refusal = readerRefusal(status.value);
  if (refusal) return refusal;
  if (conflict.value) return 'Choose which version to keep.';
  if (imageRefusal.value) return imageRefusal.value;
  if (!draft.value?.title.trim()) return 'Add a title to save this story.';
  if (!draft.value.slug.trim()) return 'Add an address to save this story.';
  if (refusals.value[0]) return refusals.value[0];
  return detail.value && !hasUnsavedEdits.value ? 'All changes saved' : null;
});

onMounted(async () => {
  void editor.loadLibraries();
  if (id.value) await editor.load(id.value);
  else {
    if (!store.topics.value.length) await store.loadTopics();
    editor.startNew(store.topics.value[0]?.key ?? 'pieces');
  }
  loaded.value = true;
});

async function save(write = editor.save) {
  const wasNew = !detail.value;
  const saved = await write(note.value || undefined);
  if (!saved) return;
  note.value = '';
  // The guard reads the saved state on the next render.
  await nextTick();
  if (wasNew) await router.replace(`/stories/${saved}`);
}
async function takeTheirs() {
  const isSure =
    !hasUnsavedEdits.value ||
    (await question.value?.confirm({
      title: ui('Drop your edits of “{title}”?', { title: title.value }),
      description: 'What you typed is lost.',
      action: 'Take theirs',
    }));
  if (!isSure) return;
  links.value?.closeImageTools();
  editor.takeTheirs();
}
async function discard() {
  const isSure = await question.value?.confirm({
    title: ui('Discard your changes to “{title}”?', { title: title.value }),
    description: 'The story goes back to its last saved version. What you typed since then is lost.',
    action: 'Discard changes',
  });
  if (!isSure) return;
  links.value?.closeImageTools();
  editor.reset();
}
async function createEdition(language: string) {
  const created = await editor.translate(language);
  await nextTick();
  if (created) await router.push(`/stories/${created}`);
}
async function publish() {
  if (!draft.value) return;
  const isSure = await question.value?.confirm({
    title: ui('Publish “{title}”?', { title: title.value }),
    description: ui('It goes live at {path} at once.', { path: publicationPath(draft.value) }),
    action: 'Publish now',
  });
  if (isSure) await editor.publish();
}
async function schedule(wallTime: string) {
  if (!draft.value) return;
  const isSure = await question.value?.confirm({
    title: ui('Schedule “{title}”?', { title: title.value }),
    description: ui('It goes live by itself at {path} on {when}, Tashkent time.', {
      path: publicationPath(draft.value),
      when: formatWhen(TashkentExtensions.toInstant(wallTime)),
    }),
    action: 'Schedule',
  });
  if (isSure) await editor.schedule(wallTime);
}
async function unpublish() {
  const isLive = status.value === 'published';
  // Bringing an archived story back as a draft takes nothing off the site.
  const isSure =
    status.value === 'archived' ||
    (await question.value?.confirm(
      isLive
        ? {
            title: ui('Take “{title}” off the site?', { title: title.value }),
            description:
              'Its page stops working for readers until you publish it again. The text stays here as a draft.',
            action: 'Move to draft',
          }
        : {
            title: ui('Cancel the schedule of “{title}”?', { title: title.value }),
            description: 'The story becomes a draft and does not go live by itself.',
            action: 'Move to draft',
          },
    ));
  if (isSure) await editor.unpublish();
}
async function archive() {
  const isSure = await question.value?.confirm({
    title: ui('Archive “{title}”?', { title: title.value }),
    description:
      status.value === 'published'
        ? 'Its page leaves the site at once. You can bring the story back as a draft later.'
        : 'It leaves the working stories. You can bring it back as a draft later.',
    action: 'Archive',
  });
  if (isSure) await editor.archive();
}
async function restore(revision: number) {
  const isSure = await question.value?.confirm({
    title: ui('Restore revision {revision} of “{title}”?', { revision, title: title.value }),
    description:
      status.value === 'published'
        ? 'The live page shows its text at once. The current version stays in the history. A revision whose topic was deleted cannot be restored.'
        : 'Its text replaces the current one, which stays in the history. A revision whose topic was deleted cannot be restored.',
    action: 'Restore',
  });
  if (!isSure) return;
  links.value?.closeImageTools();
  await editor.restore(revision);
}
</script>

<template>
  <UnsavedChangesGuard :is-dirty="hasUnsavedEdits || busy" />
  <ConfirmModal ref="question" />
  <div class="mb-4 flex justify-end">
    <Button
      v-if="id"
      variant="outline"
      :is-disabled="busy || loading || refreshing || hasUnsavedEdits"
      :is-loading="refreshing"
      @click="refresh()"
      >{{ ui('Refresh') }}</Button
    >
  </div>
  <EditorSkeleton v-if="loading && !draft" />
  <section v-if="draft" :aria-busy="loading || refreshing">
    <RouterLink to="/" class="btn-ghost -ml-3 mb-3"
      ><Icon :icon="ArrowLeft" :size="15" />{{ ui('Stories') }}</RouterLink
    >
    <h1 class="font-editorial text-4xl tracking-tight">{{ draft.title || ui('New story') }}</h1>
    <p class="mt-2 flex flex-wrap items-center gap-2 text-sm text-muted-foreground">
      <StatusBadge :status="status" />
      <span v-if="detail">{{ ui('version') }} {{ detail.revision }}</span>
      <span>{{ stats.words }} {{ ui('words ·') }} {{ stats.minutes }} {{ ui('min read') }}</span>
      <a
        v-if="status === 'published' && detail"
        :href="publicationPath(detail.document)"
        target="_blank"
        rel="noopener"
        class="text-primary underline"
        >{{ ui('open on site') }}</a
      >
    </p>

    <p v-if="editRefusal" class="mt-4 text-sm text-warning">{{ ui(editRefusal) }}</p>
    <div class="mt-6 grid grid-cols-1 gap-6 2xl:grid-cols-[minmax(0,1fr)_minmax(460px,0.9fr)]">
      <!-- The acts beside the fields say on their own why they are off, and keep the keyboard focus. -->
      <fieldset :disabled="isLocked" class="min-w-0 space-y-6 border-0 p-0">
        <StoryPublicationSection v-model:draft="draft" :is-locked="isLocked" @pending-text="pendingText = $event" />
        <StoryMainSection
          v-model:draft="draft"
          :is-locked="isLocked"
          :is-live="status === 'published'"
          @title-input="editor.titleChanged()"
          @slug-input="editor.slugEdited()"
        />
        <StoryTextSection v-model:draft="draft" :is-locked="busy || !canEdit" />
        <StoryClosingSection v-model:draft="draft" />
        <StorySourcesSection v-model:draft="draft" />
        <StoryLinksSection
          ref="links"
          v-model:draft="draft"
          :story-key="id ?? 'new'"
          :media="editor.media.value"
          :products="editor.products.value"
          :stories="editor.stories.value"
          :failed="editor.failed"
          :can-edit="canEdit"
          :is-locked="isLocked"
          :upload="editor.upload"
          @image-busy="imageBusy = $event"
          @pending-image-edits="pendingImageEdits = $event"
          @image-stored="editor.addMedia"
          @retry="editor.loadLibraries()"
        />
      </fieldset>

      <aside class="space-y-6 2xl:sticky 2xl:top-6 2xl:self-start">
        <StoryPublishingPanel
          :detail="detail"
          :blockers="blockers"
          :refusals="refusals"
          :return-refusal="editor.returnRefusal.value"
          :approval-refusal="approvalRefusal"
          :has-unsaved-edits="hasUnsavedEdits"
          :is-busy="isHeld"
          :preview-url="previewUrl"
          @publish="publish"
          @schedule="schedule"
          @unpublish="unpublish"
          @archive="archive"
        />
        <StoryEditionsPanel
          v-if="detail"
          :detail="detail"
          :stories="editor.stories.value"
          :has-failed="editor.failed.stories"
          :refusal="editionRefusal"
          @create="createEdition"
          @retry="editor.loadLibraries()"
        />
        <section v-if="previewUrl" class="panel p-0" :aria-label="ui('Live preview')">
          <div class="flex items-center justify-between border-b border-border px-4 py-2 text-xs text-muted-foreground">
            <span>{{ ui('Saved revision preview') }}</span>
            <a :href="previewUrl" target="_blank" rel="noopener" class="text-primary">{{ ui('in a new window') }}</a>
          </div>
          <iframe
            :key="previewUrl"
            :src="previewUrl"
            :title="ui('Story preview')"
            class="h-[70vh] w-full rounded-b-2xl bg-white"
          ></iframe>
        </section>
        <StoryHistoryPanel
          v-if="detail && (editor.history.value.length || editor.historyFailed.value)"
          :history="editor.history.value"
          :revision="detail.revision"
          :has-failed="editor.historyFailed.value"
          :refusal="restoreRefusal"
          @restore="restore"
          @retry="editor.loadHistory()"
        />
      </aside>
    </div>
    <StorySaveBar
      v-model:note="note"
      :has-unsaved-edits="hasUnsavedEdits"
      :is-saving="busy || (loading && !refreshing)"
      :save-refusal="saveRefusal"
      :can-discard="(dirty || pendingText) && detail !== null && !imageBusy"
      :is-live="status === 'published'"
      :conflict="conflict"
      :overlaps="editor.overlaps.value"
      :doubles="editor.doubles.value"
      :keep-refusal="keepRefusal"
      :preview-url="previewUrl"
      @save="save()"
      @discard="discard"
      @keep="save(editor.keepMine)"
      @take="takeTheirs"
    />
  </section>
  <p v-else-if="loaded && !loading" class="query-label" role="status">
    {{ ui('Content unavailable. Try refreshing.') }}
  </p>
</template>
