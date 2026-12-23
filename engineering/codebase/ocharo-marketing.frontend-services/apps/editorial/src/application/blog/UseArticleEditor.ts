import { computed, ref, shallowRef } from 'vue';
import { integrationSession } from '@ocharomarketing/connect';
import { requestFailureMessage } from '@ocharomarketing/connect/RequestFeedback';
import { TashkentExtensions } from '@ocharomarketing/connect/TashkentExtensions';
import { useUiLocale } from '@ocharomarketing/connect/UseUiLocale';
import { useVersionedForm } from '@ocharomarketing/connect/UseVersionedForm';
import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';
import { ResultExtensions, type Result } from '@wod-sdk-beta/fe/foundation/results';
import type { ArticleDetail, ArticleInput, RevisionSummary } from '../../domain/blog/BlogModels';
import {
  emptyArticle,
  publishBlockers,
  readingStats,
  returnRefusal,
  saveRefusals,
  slugify,
  toInput,
} from '../../domain/blog/BlogRules';
import { ConflictExtensions } from '../../domain/blog/ConflictExtensions';
import { blogApi } from '../../integration/blog';
import { BothShownNotice, useBlogStore } from './BlogStore';
import { useSiteRights } from './UseSiteRights';
import { useStoryLibraries } from './UseStoryLibraries';

/** The result of one story write. */
type StoryWrite = Awaited<ReturnType<typeof blogApi.update>>;

/** Edits one story: load, dirty tracking, save, save conflicts, lifecycle commands, libraries and history. */
export function useArticleEditor() {
  const store = useBlogStore();
  const { formatWhen } = useUiLocale();
  const { editRefusal, approvalRefusal } = useSiteRights();
  const libraries = useStoryLibraries();
  /** The note the next save leaves in the history. */
  let changeSummary: string | undefined;
  const edit = useVersionedForm<ArticleInput, ArticleDetail>({
    toForm: ({ document, revision }) => toInput(document, revision),
    merge: ConflictExtensions.mergeStory,
    read: ({ id }) => read(id),
    save: (edits, { id, revision }) =>
      confirm(blogApi.update(id, { ...edits, changeSummary, expectedRevision: revision })),
    create: (edits) => confirm(blogApi.create({ ...edits, changeSummary })),
    recover,
    onRefused: (failure) => store.fail(requestFailureMessage(failure)),
  });
  const { saved: detail, form: draft, conflict, overlaps, doubles, isDirty: dirty } = edit;
  /** Whether a publishing act runs. */
  const isActing = ref(false);
  const busy = computed(() => edit.isSaving.value || isActing.value);
  const loading = ref(false);
  const history = shallowRef<RevisionSummary[]>([]);
  const historyFailed = ref(false);
  const previewNonce = ref(0);
  const slugTouched = ref(false);
  let historyReads = 0;

  const stats = computed(() => (draft.value ? readingStats(draft.value) : { words: 0, minutes: 1 }));
  const blockers = computed(() => (draft.value ? publishBlockers(draft.value) : []));
  const refusals = computed(() => (draft.value ? saveRefusals(draft.value) : []));
  const returning = computed(() => (detail.value ? returnRefusal(detail.value.document, store.topicKeys.value) : null));

  /** Follows the stored version on screen: its address, its preview and its topic. */
  function follow() {
    slugTouched.value = true;
    previewNonce.value += 1;
    // Someone may have made the story's topic after this tab read the topics.
    if (detail.value && store.topicKeys.value?.includes(detail.value.document.topic) === false)
      void store.reloadTopics();
  }

  /** Reads the saved revisions; nothing waits for them, and only the newest read counts. */
  async function loadHistory(id = detail.value?.id) {
    if (!id) return;
    const read = ++historyReads;
    const result = await blogApi.revisions(id);
    if (read !== historyReads) return;
    historyFailed.value = !result.ok;
    if (result.ok) history.value = result.value;
  }

  async function read(id: string) {
    loading.value = true;
    const result = await blogApi.get(id);
    loading.value = false;
    return result;
  }

  /** Reads a written story again; without that read, the write's own answer shows what is stored. */
  async function confirm(write: Promise<StoryWrite>): Promise<StoryWrite> {
    const written = await write;
    if (!written.ok) return written;
    const current = await read(written.value.id);
    return current.ok ? current : written;
  }

  /** Finds the story a create without an answer made: one address belongs to one story. */
  async function recover(lost: ArticleInput): Promise<Result<ArticleDetail | null, ApiFailure>> {
    const listed = await blogApi.list({ q: lost.slug });
    if (!listed.ok) return listed;
    const summary = listed.value.find(({ slug }) => slug === lost.slug);
    if (!summary) return ResultExtensions.ok(null);
    const found = await read(summary.id);
    return !found.ok || edit.isMine(found.value) ? found : ResultExtensions.ok(null);
  }

  /** Runs a publishing act on the stored story; a version saved meanwhile opens instead. */
  async function run(act: (story: ArticleDetail) => Promise<StoryWrite>, message: string) {
    const story = detail.value;
    if (!story || busy.value) return false;
    isActing.value = true;
    try {
      const result = await confirm(act(story));
      if (result.ok) edit.adopt(result.value);
      else {
        const current = result.failure.status === 409 ? await read(story.id) : null;
        // The same revision means something else stood in the way.
        if (!current?.ok || !edit.receive(current.value)) {
          store.fail(requestFailureMessage(result.failure));
          return false;
        }
        store.fail('This story changed elsewhere. Its current version is open now; check it, then try again.');
      }
      follow();
      void loadHistory();
      if (result.ok) store.succeed(message);
      return result.ok;
    } finally {
      isActing.value = false;
    }
  }

  /** Reports a save; resolves the story's id once it is stored. */
  async function report(write: () => Promise<boolean>, summary?: string) {
    if (busy.value) return null;
    changeSummary = summary;
    if (!(await write()) || !detail.value) return null;
    follow();
    void loadHistory();
    store.succeed('Story saved.');
    return detail.value.id;
  }

  return {
    ...libraries,
    detail,
    draft,
    conflict,
    /** What both people changed since the draft started, in words. */
    overlaps,
    /** Their sections, sources and tags that may be a rewrite of mine, in words. */
    doubles,
    dirty,
    busy,
    loading,
    /** Whether the signed-in person may change the story now; without a session nobody may. */
    canEdit: computed(() => integrationSession.value?.canEdit === true),
    editRefusal,
    approvalRefusal,
    history,
    historyFailed,
    stats,
    blockers,
    refusals,
    /** Why the archived story cannot come back, or `null`. */
    returnRefusal: returning,
    previewNonce,
    loadHistory,
    async load(id: string) {
      void loadHistory(id);
      const result = await read(id);
      if (!result.ok) {
        store.fail(requestFailureMessage(result.failure));
        return false;
      }
      edit.adopt(result.value);
      follow();
      return true;
    },
    startNew(topic: string) {
      edit.start(emptyArticle(topic));
      history.value = [];
      slugTouched.value = false;
    },
    titleChanged() {
      if (draft.value && !slugTouched.value) draft.value.slug = slugify(draft.value.title);
    },
    slugEdited() {
      slugTouched.value = true;
    },
    save: (summary?: string) => report(edit.submit, summary),
    /** Lays the unsaved edits over the version saved meanwhile and saves the result. */
    keepMine(summary?: string) {
      if (doubles.value.length) store.succeed(BothShownNotice);
      return report(edit.keepMine, summary);
    },
    /** Drops the unsaved edits and opens the version saved meanwhile. */
    takeTheirs() {
      if (!conflict.value || busy.value) return;
      edit.takeTheirs();
      follow();
      void loadHistory();
    },
    publish: () => run(({ id, revision }) => blogApi.publish(id, revision), 'Story published. It is on the site now.'),
    /** Schedules the story for a date-time input's value, read as Tashkent time. */
    async schedule(wallTime: string) {
      const at = TashkentExtensions.toInstant(wallTime);
      if (at) return run(({ id, revision }) => blogApi.schedule(id, revision, at), `Scheduled: ${formatWhen(at)}.`);
      store.fail('Choose a date and time.');
      return false;
    },
    unpublish: () => run(({ id, revision }) => blogApi.unpublish(id, revision), 'The story is a draft now.'),
    archive: () => run(({ id, revision }) => blogApi.archive(id, revision), 'Story archived.'),
    restore: (revision: number) =>
      run((story) => blogApi.restore(story.id, revision, story.revision), `Revision ${revision} restored.`),
    async translate(language: string) {
      const d = detail.value;
      if (!d || busy.value) return null;
      isActing.value = true;
      const result = await blogApi.translate(d.id, language);
      isActing.value = false;
      if (!result.ok) {
        store.fail(requestFailureMessage(result.failure));
        return null;
      }
      store.succeed('Edition draft created. Translate its text, then publish it.');
      return result.value.id;
    },
    reset() {
      edit.discard();
      follow();
    },
  };
}
