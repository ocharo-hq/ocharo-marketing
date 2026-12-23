import { computed, proxyRefs, ref, shallowRef, watch } from 'vue';
import { requestFailureMessage } from '@ocharomarketing/connect/RequestFeedback';
import { useVersionedForm } from '@ocharomarketing/connect/UseVersionedForm';
import { ApiFailureFactory, type ApiFailure } from '@wod-sdk-beta/fe/foundation/http';
import { ResultExtensions, type Result } from '@wod-sdk-beta/fe/foundation/results';
import type { TopicDocument } from '../../domain/blog/BlogModels';
import { emptyTopic, topicRefusal } from '../../domain/blog/BlogRules';
import { ConflictExtensions } from '../../domain/blog/ConflictExtensions';
import { blogApi } from '../../integration/blog';
import { useBlogStore } from './BlogStore';
import { useSiteRights } from './UseSiteRights';

/** Represents one topic being edited: its stored version, the edits and the state of their save. */
export type TopicRow = ReturnType<typeof createTopicRow>;

/** @internal Creates the row of a stored topic, or of a new one that starts from `topic`. */
function createTopicRow(id: number, topic: TopicDocument, isStored: boolean) {
  const store = useBlogStore();
  /** Whether someone else deleted the topic under the edits. */
  const isDeleted = ref(false);
  /** The list tells what is stored of the topic, so it is read again and the row follows it. */
  const reread = async (): Promise<Result<readonly TopicDocument[], ApiFailure>> =>
    (await store.reloadTopics())
      ? ResultExtensions.ok(store.topics.value)
      : ResultExtensions.fail(ApiFailureFactory.create('transport'));
  const edit = useVersionedForm<TopicDocument, TopicDocument>({
    toForm: (stored) => stored,
    merge: ConflictExtensions.mergeTopic,
    async read({ key }) {
      const stored = await reread();
      if (!stored.ok) return stored;
      const topic = stored.value.find((other) => other.key === key);
      isDeleted.value = !topic;
      return topic ? ResultExtensions.ok(topic) : ResultExtensions.fail(ApiFailureFactory.create('protocol'));
    },
    save: (edits, { revision }) => blogApi.saveTopic({ ...edits, revision }),
    create: (edits) => blogApi.saveTopic({ ...edits, revision: 0 }),
    async recover() {
      const stored = await reread();
      return stored.ok ? ResultExtensions.ok(null) : stored;
    },
    onRefused(failure) {
      if (isDeleted.value) return;
      if (edit.saved.value || failure.status !== 409) return store.fail(requestFailureMessage(failure));
      store.fail(`A topic with the key “${edit.form.value?.key}” already exists. Choose another key.`);
      void store.loadTopics();
    },
  });
  if (isStored) edit.adopt(topic);
  else edit.start(topic);
  const isDeleting = ref(false);
  return proxyRefs({
    /** The row's identity; a new topic has no key yet. */
    id,
    ...edit,
    isDeleted,
    isDeleting,
    isBusy: computed(() => edit.isSaving.value || isDeleting.value),
  });
}

/** Manages the topics as rows that are edited and saved one by one. */
export function useTopicEditor() {
  const store = useBlogStore();
  const { approvalRefusal } = useSiteRights();
  const rows = shallowRef<readonly TopicRow[]>([]);
  let nextId = 0;
  const isDirty = computed(() => rows.value.some((row) => row.isDirty));
  const isBusy = computed(() => rows.value.some((row) => row.isBusy));

  /** Finds the new row a stored topic came from: its save runs now, or its answer was lost. */
  function newRowOf(topic: TopicDocument): TopicRow | undefined {
    return rows.value.find(
      (row) => !row.saved && (row.isMine(topic) || (row.isSaving && !row.unheard && row.form?.key === topic.key)),
    );
  }

  /** Takes the stored list: a newer version replaces a row without edits, or waits beside them. */
  function follow(stored: readonly TopicDocument[]) {
    const known = new Map(rows.value.flatMap((row) => (row.saved ? [[row.saved.key, row]] : [])));
    const listed = stored.map((topic) => {
      const row = known.get(topic.key) ?? newRowOf(topic);
      known.delete(topic.key);
      if (!row) return createTopicRow(nextId++, topic, true);
      if (row.saved) row.receive(topic);
      else row.recover(topic);
      // A stored topic keeps the key it was first saved under.
      if (row.form && (row.saved || row.conflict)) row.form.key = topic.key;
      return row;
    });
    const removed = [...known.values()].filter((row) => row.isDirty);
    const added = rows.value.filter((row) => !row.saved && !listed.includes(row));
    rows.value = [...listed, ...removed, ...added];
  }
  watch(store.topics, follow, { immediate: true, flush: 'sync' });

  /** Drops a row from the list. */
  function drop(row: TopicRow) {
    rows.value = rows.value.filter((other) => other.id !== row.id);
  }

  /** Reports what came of a save: the stored topic's name, and its key when that is not the one typed. */
  async function report(row: TopicRow, write: Promise<boolean>, key: string) {
    if (!(await write) || !row.saved) return;
    const { name, key: storedKey } = row.saved;
    if (!(await store.reloadTopics()))
      return store.fail(`Topic “${name}” is saved, but the list could not refresh. Reload the page.`);
    store.succeed(
      key === storedKey
        ? `Topic “${name}” saved.`
        : `Topic “${name}” saved under the key “${storedKey}”: an earlier save had stored it already.`,
    );
  }

  async function save(row: TopicRow, write = row.submit) {
    if (!row.form || row.isBusy) return;
    const others = rows.value.flatMap((other) => (other.id !== row.id && other.saved ? [other.saved.key] : []));
    const refusal = topicRefusal(row.form, others);
    if (refusal) return store.fail(refusal);
    await report(row, write(), row.form.key);
  }

  return {
    rows,
    isDirty,
    isBusy,
    approvalRefusal,
    add() {
      rows.value = [...rows.value, createTopicRow(nextId++, emptyTopic(rows.value.length), false)];
    },
    save: (row: TopicRow) => save(row),
    /** Drops a row that was never stored. */
    drop,
    /** Lays a row's edits over the version saved meanwhile, or creates the deleted topic again, and saves it. */
    async keepMine(row: TopicRow) {
      if (!row.isDeleted) return save(row, row.keepMine);
      row.saved = null;
      row.isDeleted = false;
      await save(row);
    },
    /** Drops a row's edits and shows the version saved meanwhile. */
    takeTheirs(row: TopicRow) {
      if (row.isDeleted) drop(row);
      else row.takeTheirs();
    },
    /** Deletes a stored topic; tells whether it is gone. */
    async remove(row: TopicRow) {
      if (!row.saved || row.isBusy) return;
      row.isDeleting = true;
      const result = await blogApi.deleteTopic(row.saved.key);
      row.isDeleting = false;
      if (!result.ok) return store.fail(requestFailureMessage(result.failure));
      drop(row);
      if (await store.reloadTopics()) store.succeed('Topic deleted.');
      else store.fail('The topic is deleted, but the list could not refresh. Reload the page.');
    },
  };
}
