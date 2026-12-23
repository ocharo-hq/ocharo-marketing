import { FailureExtensions } from '@ocharomarketing/connect/FailureExtensions';
import { requestFailureMessage } from '@ocharomarketing/connect/RequestFeedback';
import { computed, inject, ref, shallowReactive, shallowRef, type InjectionKey } from 'vue';

import type { ApiFailure } from '@wod-sdk-beta/fe/foundation/http';
import { ResultExtensions, type Result } from '@wod-sdk-beta/fe/foundation/results';

import type {
  ChannelStrategyModel,
  EngagementInput,
  AutomationSettingsModel,
  CardCompositionModel,
  ChannelType,
  LocaleType,
  GenerationJobModel,
  WorkspaceModel,
} from '../../domain/marketing';
import {
  marketingApi,
  type BulkDraftCreateApiRequest,
  type DraftCreateUpdateApiRequest,
  type GenerationCreateApiRequest,
  type QueuePublicationApiRequest,
  type SourceAnalysisCreateApiRequest,
  type StoryDraftCreateApiRequest,
} from '../../integration/common';
import { createIntents } from './Intents';
import { RefusalExtensions } from './RefusalExtensions';

/** @internal The statuses of a job that has not finished. */
const PendingStatuses: readonly string[] = ['queued', 'running'];
/** @internal The refusals a post's editor explains itself: a missing post and a version that moved on. */
const EditorStatuses: readonly number[] = [404, 409];
/** @internal The refusal a versioned form explains itself: a version that moved on. */
const FormStatuses: readonly number[] = [409];
/** @internal The refusals that say the desk on screen is out of date. */
const OutdatedStatuses: readonly number[] = [404, 409];
/** @internal How long the desk is read again after an answer was lost (ms). */
const RereadMs = 10_000;
/** @internal The English source of a write without an answer that a person may send again. */
const UnheardRepeatable =
  'No answer came back, so this may be done already. What you entered is still here; try again, nothing is done twice.';
/** @internal The English source of a write without an answer that would run a second time. */
const UnheardOnce = 'No answer came back, so this may be done already. Check the current state before you try again.';
/** @internal The English source of a paid request whose answer is lost for good. */
const LostPaid = 'The answer to this request is lost, and it may be paid for. Trying again asks, and pays, anew.';

/** Defines how the desk reports one write. */
export interface WriteOptions<T> {
  /** The statuses the caller explains itself. */
  readonly ownStatuses?: readonly number[];
  /** Whether the caller shows this refusal, so no toast repeats it; asked after the desk was read again. */
  readonly isShownByCaller?: (failure: ApiFailure) => boolean;
  /** Whether a repeated request does nothing twice. */
  readonly isRepeatable?: boolean;
  /** The plan whose delivery the write concerns. */
  readonly planId?: string;
  /** Finds what the write left on the desk, read again after its answer was lost. */
  readonly recover?: (workspace: WorkspaceModel) => T | undefined;
}

/** @internal Whether a job waits or runs. */
function isPending(job: GenerationJobModel): boolean {
  return PendingStatuses.includes(job.status);
}

/** Creates the explicit workspace state and safe mutation coordinator. */
export function createMarketingWorkspace(navigate: (path: string) => void) {
  const reviewedCopy = shallowRef<{ analysisId: string; revision: number; text: string } | null>(null);
  const workspace = shallowRef<WorkspaceModel | null>(null);
  const loading = ref(true);
  const error = ref<string | null>(null);
  /** Why the desk itself is refused to this account, `null` unless it is. */
  const refusal = shallowRef<string | null>(null);
  const notice = ref<string | null>(null);
  const busy = ref<string | null>(null);
  const pendingJobs = computed(() => workspace.value?.generationJobs.some(isPending) ?? false);
  /** How many workspace reads started. */
  let startedReads = 0;
  /** Which of them is on screen. */
  let shownRead = 0;
  /** How many reads the operator waits for. */
  let awaitedReads = 0;
  /** The plans whose last write brought no answer, each with the last read started by then. */
  const unheardPlans = shallowReactive(new Map<string, number>());
  const once = createIntents();

  /** Resolves an actionable message without exposing unexpected server diagnostics. */
  function failureMessage(failure: ApiFailure): string {
    return requestFailureMessage(failure);
  }

  /** Resolves the message for a write; one without an answer is never called failed. */
  function writeFailureMessage(failure: ApiFailure, isRepeatable = false): string {
    if (RefusalExtensions.isLost(failure)) return LostPaid;
    if (!FailureExtensions.isUnheard(failure)) return failureMessage(failure);
    return isRepeatable ? UnheardRepeatable : UnheardOnce;
  }

  /** Refreshes recorded state without inventing a fallback workspace; an answer older than the shown one is dropped. */
  async function refresh(quiet = false, signal?: AbortSignal) {
    const result = await read(quiet, signal);
    const isDropped = result.ok || result.failure.code === 'cancelled' || signal?.aborted;
    if (!isDropped) {
      const message = failureMessage(result.failure);
      // Kept from the message itself: the app's error channel clears `error` as it is set.
      refusal.value = result.failure.status === 403 ? message : null;
      error.value = message;
    }
    return result;
  }

  /** Reads the desk; a failed read changes nothing on screen. */
  async function read(quiet: boolean, signal?: AbortSignal) {
    const own = ++startedReads;
    if (!quiet) {
      awaitedReads++;
      loading.value = true;
    }
    try {
      const result = await marketingApi.getWorkspace(signal);
      if (!result.ok || own < shownRead || signal?.aborted) return result;
      shownRead = own;
      workspace.value = result.value;
      refusal.value = null;
      for (const [planId, last] of unheardPlans) if (own > last) unheardPlans.delete(planId);
      if (!quiet) error.value = null;
      return result;
    } finally {
      if (!quiet) awaitedReads--;
      loading.value = awaitedReads > 0;
    }
  }

  /** Reads the unfinished jobs, and the workspace again once one of them finished. */
  async function pollJobs(signal?: AbortSignal): Promise<void> {
    const waited = workspace.value?.generationJobs.filter(isPending) ?? [];
    if (!waited.length) return;
    const result = await marketingApi.getPendingJobs(signal);
    // The next poll asks again, so a missed one stays quiet.
    if (!result.ok || signal?.aborted) return;
    const statuses = new Map(result.value.map((job) => [job.id, job.status]));
    if (waited.some((job) => !statuses.has(job.id))) {
      await refresh(true, signal);
      return;
    }
    if (!workspace.value || waited.every((job) => statuses.get(job.id) === job.status)) return;
    workspace.value = {
      ...workspace.value,
      generationJobs: workspace.value.generationJobs.map((job) =>
        isPending(job) ? { ...job, status: statuses.get(job.id) ?? job.status } : job,
      ),
    };
  }

  /** Runs one request under its label, with nothing older left on screen. */
  async function run<T>(label: string, operation: () => Promise<T>): Promise<T> {
    busy.value = label;
    error.value = null;
    notice.value = null;
    try {
      return await operation();
    } finally {
      busy.value = null;
    }
  }

  /** Reads the workspace after an accepted write; a failed read never puts the write in doubt. */
  async function reload(): Promise<void> {
    const message = 'Saved successfully. The current view could not refresh. Your local edits are preserved.';
    try {
      const current = await refresh();
      if (!current.ok) error.value = message;
    } catch {
      error.value = message;
    }
  }

  /** Reads the desk again after a write whose answer was lost; resolves what it left there. */
  async function lookUp<T>({ planId, recover }: WriteOptions<T>): Promise<T | undefined> {
    const current = await read(true, AbortSignal.timeout(RereadMs));
    const found = current.ok ? recover?.(current.value) : undefined;
    if (found === undefined && planId) unheardPlans.set(planId, startedReads);
    return found;
  }

  /** Reports command outcomes and reloads the persisted workspace on success, or when it proved to be out of date. */
  function execute<T>(label: string, operation: () => Promise<Result<T, ApiFailure>>, options: WriteOptions<T> = {}) {
    return run(label, async (): Promise<Result<T, ApiFailure>> => {
      const result = await operation();
      if (result.ok) {
        await reload();
        return result;
      }
      const { failure } = result;
      if (options.ownStatuses?.includes(failure.status)) return result;
      if (FailureExtensions.isUnheard(failure)) {
        const found = await lookUp(options);
        if (found !== undefined) return ResultExtensions.ok(found);
      } else if (OutdatedStatuses.includes(failure.status)) await read(true, AbortSignal.timeout(RereadMs));
      if (!options.isShownByCaller?.(failure)) error.value = writeFailureMessage(failure, options.isRepeatable);
      return result;
    });
  }

  /** Reports the outcome of a request that leaves the workspace as it is. */
  function query<T>(label: string, operation: () => Promise<Result<T, ApiFailure>>, isWrite = false) {
    return run(label, async () => {
      const result = await operation();
      if (!result.ok)
        error.value = isWrite ? writeFailureMessage(result.failure, true) : failureMessage(result.failure);
      return result;
    });
  }

  return {
    workspace,
    reviewedCopy,
    loading,
    error,
    refusal,
    notice,
    busy,
    pendingJobs,
    navigate,
    refresh,
    pollJobs,
    execute,
    query,
    once,
    failureMessage,
    writeFailureMessage,
    /** Tells whether a write on the plan's delivery may be done although the desk does not show it. */
    isUnheardPlan: (planId: string) => unheardPlans.has(planId),
    getOperations: (signal?: AbortSignal) => marketingApi.getOperations(signal),
    getChannelStrategies: (signal?: AbortSignal) => marketingApi.getChannelStrategies(signal),
    saveChannelStrategy: (body: ChannelStrategyModel) =>
      execute('channel', () => marketingApi.saveChannelStrategy(body), {
        ownStatuses: FormStatuses,
        isRepeatable: true,
      }),
    recordEngagement: (body: EngagementInput) =>
      execute('engagement', () => marketingApi.recordEngagement(body), { isRepeatable: true }),
    verifyConnection: (id: string) => execute('verify', () => marketingApi.verifyConnection(id)),
    queuePublication: (id: string, body: QueuePublicationApiRequest, isReviewOpen: () => boolean) =>
      execute('queue', () => marketingApi.queuePublication(id, body), {
        isRepeatable: true,
        isShownByCaller: ({ status }) => status === 409 && isReviewOpen(),
        planId: id,
        recover: ({ publicationOperations }) => publicationOperations?.find((item) => item.id === body.operationId),
      }),
    reconcilePublication: (id: string) => execute('reconcile', () => marketingApi.reconcilePublication(id)),
    getMetrics: (id: string, signal?: AbortSignal) => marketingApi.getMetrics(id, signal),
    refreshMetrics: (id: string) => execute('metrics', () => marketingApi.refreshMetrics(id)),
    getSourceAnalyses: (signal?: AbortSignal) => marketingApi.getSourceAnalyses(signal),
    analyzeSources: (body: SourceAnalysisCreateApiRequest) =>
      execute('analysis', () => marketingApi.analyzeSources(body), { isRepeatable: true }),
    reviewSourceAnalysis: (id: string, revision: number, text: string) =>
      execute('review', () => marketingApi.reviewSourceAnalysis(id, revision, text), {
        ownStatuses: FormStatuses,
        isRepeatable: true,
      }),
    createDraft: (body: DraftCreateUpdateApiRequest) =>
      execute('save', () => once('create', body, (operationId) => marketingApi.createDraft(body, operationId)), {
        ownStatuses: EditorStatuses,
        isRepeatable: true,
      }),
    updateDraft: (id: string, body: DraftCreateUpdateApiRequest) =>
      execute('save', () => marketingApi.updateDraft(id, body), { ownStatuses: EditorStatuses, isRepeatable: true }),
    approveDraft: (id: string, revision: number) =>
      execute('approve', () => marketingApi.approveDraft(id, revision), {
        ownStatuses: EditorStatuses,
        isRepeatable: true,
        recover: ({ drafts }) =>
          drafts.find((draft) => draft.id === id && draft.revision === revision && draft.approvedRevision === revision),
      }),
    scheduleDraft: (id: string, revision: number, channel: ChannelType, time: string) =>
      execute('schedule', () => marketingApi.scheduleDraft(id, revision, channel, time), {
        ownStatuses: EditorStatuses,
        isRepeatable: true,
        recover: ({ schedules }) =>
          schedules.find(
            (plan) =>
              plan.draftId === id &&
              plan.draftRevision === revision &&
              plan.channel === channel &&
              plan.status === 'planned' &&
              Date.parse(plan.scheduledAt) === Date.parse(time),
          ),
      }),
    exportDraft: (id: string) => query('export', () => marketingApi.exportDraft(id)),
    exportAtlas: (ids: string[]) => query('atlas', () => marketingApi.exportAtlas(ids)),
    previewCard: (body: CardCompositionModel, signal?: AbortSignal) => marketingApi.previewCard(body, signal),
    renderCard: (body: CardCompositionModel) =>
      execute('render', () => once('render', body, (operationId) => marketingApi.renderCard(body, operationId)), {
        isRepeatable: true,
      }),
    scan: (text: string) => query('scan', () => marketingApi.scan(text)),
    assist: (prompt: string, operation: string, locale: LocaleType) => {
      const body = { prompt, operation, locale };
      return query('assist', () => once('assist', body, (id) => marketingApi.assist(body, id)), true);
    },
    generate: (body: GenerationCreateApiRequest) =>
      execute('generate', () => once('generate', body, (operationId) => marketingApi.generate(body, operationId)), {
        isRepeatable: true,
      }),
    upload: (file: File, provenance: string, role: string) => {
      const input = [file.name, file.size, file.lastModified, file.type, provenance, role];
      return execute(
        'upload',
        () => once('upload', input, (operationId) => marketingApi.upload(file, provenance, role, operationId)),
        { isRepeatable: true },
      );
    },
    importCreative: (manifest: File, image: File, productId: string) =>
      execute('import', () => marketingApi.importCreative(manifest, image, productId)),
    syncCatalogue: () => execute('catalogue', () => marketingApi.syncCatalogue(), { isRepeatable: true }),
    getAutomation: (signal?: AbortSignal) => marketingApi.getAutomation(signal),
    saveAutomation: (body: AutomationSettingsModel) =>
      execute('automation', () => marketingApi.saveAutomation(body), { ownStatuses: FormStatuses, isRepeatable: true }),
    getAutomationStatus: (signal?: AbortSignal) => marketingApi.getAutomationStatus(signal),
    fillSlots: (days: number) =>
      execute('fill', () => once('fill', days, (operationId) => marketingApi.fillSlots(days, operationId)), {
        isRepeatable: true,
      }),
    createDrafts: (body: BulkDraftCreateApiRequest) =>
      execute('drafts', () => once('drafts', body, (operationId) => marketingApi.createDrafts(body, operationId)), {
        isRepeatable: true,
      }),
    renderCaption: (productId: string, locale: LocaleType) =>
      query('caption', () => marketingApi.renderCaption(productId, locale)),
    getBlogStories: (signal?: AbortSignal) => marketingApi.getBlogStories(signal),
    draftFromStory: (body: StoryDraftCreateApiRequest) =>
      execute('story', () => once('story', body, (operationId) => marketingApi.draftFromStory(body, operationId)), {
        isRepeatable: true,
      }),
  };
}

/** The shared workspace orchestration contract. */
export type MarketingWorkspace = ReturnType<typeof createMarketingWorkspace>;
/** The explicit application injection key. */
export const MarketingWorkspaceKey: InjectionKey<MarketingWorkspace> = Symbol('MarketingWorkspace');

/** Reads the workspace wired by the application bootstrap. */
export function useMarketingWorkspace(): MarketingWorkspace {
  const workspace = inject(MarketingWorkspaceKey);
  if (!workspace) throw new Error('Marketing workspace is not configured.');
  return workspace;
}
