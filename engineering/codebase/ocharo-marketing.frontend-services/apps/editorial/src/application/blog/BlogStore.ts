import { computed, ref, shallowRef } from 'vue';
import { requestFailureMessage } from '@ocharomarketing/connect/RequestFeedback';
import type { TopicDocument } from '../../domain/blog/BlogModels';
import { blogApi, blogLinks } from '../../integration/blog';

/** What a person is told once both versions of a record stand on the page. */
export const BothShownNotice =
  'Both versions are on the page and nothing is saved yet. Remove what you do not need, then save.';

/** App-wide Studio state: topics and the one notice/error banner. */
const topics = shallowRef<TopicDocument[]>([]);
/** Whether the last read of the topics failed. */
const topicsFailed = ref(false);
/** Whether a read of the topics succeeded since the app opened. */
const topicsRead = ref(false);
const error = ref<string | null>(null);
const notice = ref<string | null>(null);
/** The running read; a page that opens meanwhile shares it. */
let reading: Promise<string | null> | null = null;

/** The keys a story may name; `null` until the topics are read. */
const topicKeys = computed(() => (topicsRead.value ? topics.value.map((topic) => topic.key) : null));

/** Reads the topics; returns why it failed, or `null`. */
async function readTopics(): Promise<string | null> {
  const result = await blogApi.topics();
  topicsFailed.value = !result.ok;
  if (!result.ok) return requestFailureMessage(result.failure);
  topics.value = result.value;
  topicsRead.value = true;
  return null;
}

export function useBlogStore() {
  return {
    topics,
    topicKeys,
    topicsFailed,
    error,
    notice,
    links: blogLinks,
    /** Reads the topics again and reports a failure; joins a read that is already running. */
    async loadTopics() {
      reading ??= readTopics().finally(() => (reading = null));
      const failure = await reading;
      if (failure) error.value = failure;
    },
    /** Reads the topics after a write; tells whether the list is current and leaves the report to the caller. */
    async reloadTopics() {
      await reading;
      return (await readTopics()) === null;
    },
    topicName(key: string) {
      return topics.value.find((t) => t.key === key)?.short ?? key;
    },
    fail(message: string) {
      notice.value = null;
      error.value = message;
    },
    succeed(message: string) {
      error.value = null;
      notice.value = message;
    },
  };
}
