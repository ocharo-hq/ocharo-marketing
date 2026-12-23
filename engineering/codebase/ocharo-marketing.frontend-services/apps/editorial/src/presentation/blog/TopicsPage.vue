<script setup lang="ts">
import { onMounted, useTemplateRef } from 'vue';
import { Plus } from 'lucide-vue-next';

import { Icon } from '@wod-sdk-beta/fe/foundation/icons';
import ConfirmModal from '@ocharomarketing/connect/ConfirmModal.vue';
import UnsavedChangesGuard from '@ocharomarketing/connect/UnsavedChangesGuard.vue';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';

import { useBlogStore, useTopicEditor, type TopicRow } from '../../application/blog';
import ReadFailureNote from './components/ReadFailureNote.vue';
import TopicEditorItem from './components/TopicEditorItem.vue';

/** Reading sections shown in the site navigation. */
defineOptions({ name: 'TopicsPage' });
const { t: ui } = useUiLocale();
const store = useBlogStore();
const editor = useTopicEditor();
const { rows, isDirty, isBusy, approvalRefusal } = editor;
const question = useTemplateRef<InstanceType<typeof ConfirmModal>>('question');
// The rows keep their edits; the others show what is stored now.
onMounted(() => store.loadTopics());

async function remove(row: TopicRow) {
  if (!row.saved) {
    const isSure =
      !row.isDirty ||
      (await question.value?.confirm({
        title: 'Discard this new topic?',
        description: 'It was never saved. What you typed is lost.',
        action: 'Discard topic',
      }));
    if (isSure) editor.drop(row);
    return;
  }
  const isSure = await question.value?.confirm({
    title: ui('Delete the topic “{name}”?', { name: row.saved.name }),
    description:
      'Its page and its place in the site navigation go away. A topic that still holds stories is not deleted.',
    action: 'Delete topic',
  });
  if (isSure) await editor.remove(row);
}
async function takeTheirs(row: TopicRow) {
  const isSure =
    !row.isDirty ||
    (await question.value?.confirm({
      title: ui('Drop your edits of the topic “{name}”?', { name: row.saved?.name ?? row.form?.name ?? '' }),
      description: 'What you typed is lost.',
      action: 'Take theirs',
    }));
  if (isSure) editor.takeTheirs(row);
}
</script>

<template>
  <UnsavedChangesGuard :is-dirty="isDirty || isBusy" />
  <ConfirmModal ref="question" />
  <section>
    <div class="flex items-end justify-between">
      <div>
        <h1 class="font-editorial text-4xl tracking-tight">{{ ui('Topics') }}</h1>
        <p class="mt-2 text-sm text-muted-foreground">{{ ui('Site navigation and /topics/… pages.') }}</p>
        <p v-if="approvalRefusal" class="mt-2 text-sm text-warning">{{ ui(approvalRefusal) }}</p>
      </div>
      <button type="button" class="btn-primary" :disabled="approvalRefusal !== null" @click="editor.add()">
        <Icon :icon="Plus" :size="15" />{{ ui('Topic') }}
      </button>
    </div>
    <ReadFailureNote
      v-if="store.topicsFailed.value"
      class="mt-6"
      :message="rows.length ? 'This list could not refresh. It may be out of date.' : 'The topics could not load.'"
      @retry="store.loadTopics()"
    />
    <ul class="mt-6 space-y-3">
      <TopicEditorItem
        v-for="row in rows"
        :key="row.id"
        :row="row"
        :approval-refusal="approvalRefusal"
        @save="editor.save(row)"
        @remove="remove(row)"
        @keep="editor.keepMine(row)"
        @take="takeTheirs(row)"
      />
    </ul>
  </section>
</template>
