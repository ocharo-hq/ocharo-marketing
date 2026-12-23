import { watch, type Ref } from 'vue';

import { createFeedbackBus, NoticeTone } from '@wod-sdk-beta/fe/feedback';

import { integrationError, integrationIdentityChanged } from './session';
import { useUiLocale } from './UseUiLocale';

/** The app's one feedback stream. */
export const feedbackBus = createFeedbackBus();

// Another person must not read the earlier one's toasts.
watch(integrationIdentityChanged, (changed) => changed && feedbackBus.reset(), { flush: 'sync' });

/** @internal How long a notice stays (ms). */
const NoticeDurationMs = 10_000;

/** Reports one display-safe message as a toast; a repeated `id` replaces the last. */
export function notifyFeedback(
  message: string,
  id: string,
  tone: typeof NoticeTone.Info | typeof NoticeTone.Danger = NoticeTone.Info,
): void {
  // An answer to the earlier person's act may still arrive; only the session speaks to the next one.
  if (integrationIdentityChanged.value && message !== integrationError.value) return;
  const { t } = useUiLocale();
  feedbackBus.notify(
    tone === NoticeTone.Danger
      ? {
          id,
          tone,
          title: t('Could not complete the request'),
          description: t(message),
          durationMs: NoticeDurationMs,
        }
      : { id, tone, title: t(message), durationMs: NoticeDurationMs },
  );
}

/** Reports one display-safe failure message as an error toast, every time it is called. */
export function notifyError(message: string): void {
  notifyFeedback(message, message, NoticeTone.Danger);
}

/** Reports each message `error` receives; a message cleared and set again reports again. */
export function useErrorToast(error: Ref<string | null>): void {
  watch(
    error,
    (message) => {
      if (message) notifyError(message);
    },
    { immediate: true, flush: 'sync' },
  );
}

/** Reports and clears each message `error` receives, so the same text set twice reports twice. */
export function useErrorChannel(error: Ref<string | null>): void {
  watch(
    error,
    (message) => {
      if (!message) return;
      error.value = null;
      notifyError(message);
    },
    { immediate: true, flush: 'sync' },
  );
}
