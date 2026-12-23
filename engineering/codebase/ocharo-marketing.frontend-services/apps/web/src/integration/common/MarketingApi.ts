import { integrationFetch, slowIntegrationFetch } from '@ocharomarketing/connect';
import type { QueuePublicationApiRequest } from './models/QueuePublicationApiRequest';
import type { SourceAnalysisCreateApiRequest } from './models/SourceAnalysisCreateApiRequest';
import {
  ApiFailureFactory,
  createApiClient,
  rawEnvelope,
  type ResponseEnvelope,
} from '@wod-sdk-beta/fe/foundation/http';

import type {
  AssetModel,
  AutomationRunModel,
  AutomationSettingsModel,
  BlogStoryModel,
  CardPreviewModel,
  CatalogueSyncReportModel,
  ChannelStrategyModel,
  ChannelType,
  ConnectionModel,
  CreativeImportModel,
  DraftModel,
  EngagementInput,
  EngagementObservationModel,
  GenerationJobModel,
  LocaleType,
  MetricCacheModel,
  OperationsOverviewModel,
  PendingJobModel,
  PublicationOperationModel,
  ScanModel,
  ScheduleModel,
  SlotFillReportModel,
  SourceAnalysisModel,
  TextSuggestionModel,
  WorkspaceModel,
} from '../../domain/marketing';
import { MarketingDecoders } from './MarketingDecoders';
import type { CardCreateApiRequest } from './models/CardCreateApiRequest';
import type { DraftCreateUpdateApiRequest } from './models/DraftCreateUpdateApiRequest';
import type { BulkDraftCreateApiRequest } from './models/BulkDraftCreateApiRequest';
import type { GenerationCreateApiRequest } from './models/GenerationCreateApiRequest';
import type { StoryDraftCreateApiRequest } from './models/StoryDraftCreateApiRequest';
import type { TextSuggestionApiRequest } from './models/TextSuggestionApiRequest';

/** Preserves structured ProblemDetails while keeping raw successful DTOs. */
export const MarketingEnvelope: ResponseEnvelope = {
  unwrap: rawEnvelope.unwrap,
  toFailure: (parsed, response) =>
    ApiFailureFactory.create(
      'http',
      response,
      typeof parsed === 'object' && parsed !== null && !Array.isArray(parsed)
        ? (parsed as Record<string, unknown>)
        : null,
    ),
};

/** Creates the same-origin marketing endpoint boundary with explicit, non-retried mutations. */
export function createMarketingApi(
  fetchImplementation: typeof fetch = integrationFetch,
  slowFetch = fetchImplementation,
) {
  const client = createApiClient({ envelope: MarketingEnvelope, retry: false, fetch: fetchImplementation });
  /** Sends the writes that wait for a file or an outside service. */
  const slowClient = createApiClient({ envelope: MarketingEnvelope, retry: false, fetch: slowFetch });
  const root = '/api/marketing';
  return {
    getOperations(signal?: AbortSignal) {
      return client.get<OperationsOverviewModel>(`${root}/operations`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.operations, value),
      });
    },
    getChannelStrategies(signal?: AbortSignal) {
      return client.get<ChannelStrategyModel[]>(`${root}/operations/channels`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.channelStrategies, value),
      });
    },
    saveChannelStrategy(body: ChannelStrategyModel) {
      return client.put<ChannelStrategyModel>(`${root}/operations/channels/${encodeURIComponent(body.channel)}`, {
        body,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.channelStrategy, value),
      });
    },
    recordEngagement(body: EngagementInput) {
      return client.post<EngagementObservationModel>(`${root}/operations/observations`, {
        body,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.engagementObservation, value),
      });
    },
    verifyConnection(id: string) {
      return slowClient.post<ConnectionModel>(`${root}/connections/${encodeURIComponent(id)}/verify`, {
        body: {},
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.connection, value),
      });
    },
    queuePublication(id: string, body: QueuePublicationApiRequest) {
      return client.post<PublicationOperationModel>(`${root}/schedules/${encodeURIComponent(id)}/queue`, {
        body,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.publication, value),
      });
    },
    getPublication(id: string, signal?: AbortSignal) {
      return client.get<PublicationOperationModel | null>(`${root}/schedules/${encodeURIComponent(id)}/publication`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.publicationOrNone, value),
      });
    },
    reconcilePublication(id: string) {
      return slowClient.post<PublicationOperationModel>(`${root}/schedules/${encodeURIComponent(id)}/reconcile`, {
        body: {},
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.publication, value),
      });
    },
    getMetrics(id: string, signal?: AbortSignal) {
      return client.get<MetricCacheModel>(`${root}/schedules/${encodeURIComponent(id)}/metrics`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.metricCache, value),
      });
    },
    refreshMetrics(id: string) {
      return slowClient.post<MetricCacheModel>(`${root}/schedules/${encodeURIComponent(id)}/metrics/refresh`, {
        body: {},
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.metricCache, value),
      });
    },
    getSourceAnalyses(signal?: AbortSignal) {
      return client.get<SourceAnalysisModel[]>(`${root}/source-analysis`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.sourceAnalyses, value),
      });
    },
    analyzeSources(body: SourceAnalysisCreateApiRequest) {
      return slowClient.post<SourceAnalysisModel>(`${root}/source-analysis`, {
        body,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.sourceAnalysis, value),
      });
    },
    reviewSourceAnalysis(id: string, expectedRevision: number, text: string) {
      return client.post<SourceAnalysisModel>(`${root}/source-analysis/${encodeURIComponent(id)}/review`, {
        body: { expectedRevision, text },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.sourceAnalysis, value),
      });
    },
    getWorkspace(signal?: AbortSignal) {
      return client.get<WorkspaceModel>(`${root}/workspace`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.workspace, value),
      });
    },
    /** Reads the jobs that have not finished (`GET workspace/pending-jobs`). */
    getPendingJobs(signal?: AbortSignal) {
      return client.get<PendingJobModel[]>(`${root}/workspace/pending-jobs`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.pendingJobs, value),
      });
    },
    /** Stores a new post; the same `operationId` answers with the first one (`POST drafts`). */
    createDraft(body: DraftCreateUpdateApiRequest, operationId: string) {
      return client.post<DraftModel>(`${root}/drafts`, {
        body: { ...body, operationId },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.draft, value),
      });
    },
    /** Saves a post over the revision it started from (`PUT drafts/{id}`). */
    updateDraft(id: string, body: DraftCreateUpdateApiRequest) {
      return client.put<DraftModel>(`${root}/drafts/${encodeURIComponent(id)}`, {
        body,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.draft, value),
      });
    },
    approveDraft(id: string, expectedRevision: number) {
      return client.post<DraftModel>(`${root}/drafts/${encodeURIComponent(id)}/approve`, {
        body: { expectedRevision },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.draft, value),
      });
    },
    scheduleDraft(id: string, expectedRevision: number, channel: ChannelType, scheduledAt: string) {
      return client.post<ScheduleModel>(`${root}/drafts/${encodeURIComponent(id)}/schedule`, {
        body: { expectedRevision, channel, scheduledAt },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.schedule, value),
      });
    },
    exportDraft(id: string) {
      return client.get(`${root}/drafts/${encodeURIComponent(id)}/export`, { response: 'blob' });
    },
    exportAtlas(assetIds: string[]) {
      return slowClient.post(`${root}/atlas/export`, { body: { assetIds }, response: 'blob' });
    },
    previewCard(body: CardCreateApiRequest, signal?: AbortSignal) {
      return client.post<CardPreviewModel>(`${root}/cards/preview`, {
        body,
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.preview, value),
      });
    },
    renderCard(body: CardCreateApiRequest, operationId: string) {
      return client.post<GenerationJobModel>(`${root}/cards/render`, {
        body: { ...body, operationId },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.job, value),
      });
    },
    scan(text: string) {
      return client.post<ScanModel>(`${root}/scan`, {
        body: { text },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.scan, value),
      });
    },
    assist(body: TextSuggestionApiRequest, operationId: string) {
      return slowClient.post<TextSuggestionModel>(`${root}/assist/text`, {
        body: { ...body, operationId },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.text, value),
      });
    },
    generate(body: GenerationCreateApiRequest, operationId: string) {
      return client.post<GenerationJobModel>(`${root}/generation-jobs`, {
        body: { ...body, operationId },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.job, value),
      });
    },
    syncCatalogue() {
      return slowClient.post<CatalogueSyncReportModel>(`${root}/catalogue/sync`, {
        body: {},
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.syncReport, value),
      });
    },
    getAutomation(signal?: AbortSignal) {
      return client.get<AutomationSettingsModel>(`${root}/automation`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.automation, value),
      });
    },
    saveAutomation(body: AutomationSettingsModel) {
      return client.put<AutomationSettingsModel>(`${root}/automation`, {
        body,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.automation, value),
      });
    },
    getAutomationStatus(signal?: AbortSignal) {
      return client.get<AutomationRunModel>(`${root}/automation/status`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.automationRun, value),
      });
    },
    fillSlots(days: number, operationId: string) {
      return client.post<SlotFillReportModel>(`${root}/automation/fill`, {
        body: { days, operationId },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.fillReport, value),
      });
    },
    createDrafts(body: BulkDraftCreateApiRequest, operationId: string) {
      return client.post<DraftModel[]>(`${root}/automation/drafts`, {
        body: { ...body, operationId },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.drafts, value),
      });
    },
    renderCaption(productId: string, locale: LocaleType) {
      return client.post<{ caption: string }>(`${root}/automation/caption`, {
        body: { productId, locale },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.caption, value),
      });
    },
    getBlogStories(signal?: AbortSignal) {
      return client.get<BlogStoryModel[]>(`${root}/blog/stories`, {
        signal,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.stories, value),
      });
    },
    draftFromStory(body: StoryDraftCreateApiRequest, operationId: string) {
      return client.post<DraftModel>(`${root}/blog/stories/draft`, {
        body: { ...body, operationId },
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.draft, value),
      });
    },
    upload(file: File, provenance: string, role: string, operationId: string) {
      const body = new FormData();
      body.append('operationId', operationId);
      body.append('file', file);
      body.append('provenance', provenance);
      body.append('role', role);
      return slowClient.post<AssetModel>(`${root}/assets`, {
        body,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.asset, value),
      });
    },
    importCreative(manifest: File, image: File, productId: string) {
      const body = new FormData();
      body.append('manifest', manifest);
      body.append('image', image);
      body.append('productId', productId);
      return slowClient.post<CreativeImportModel>(`${root}/creative-imports`, {
        body,
        decode: (value) => MarketingDecoders.decode(MarketingDecoders.creativeImport, value),
      });
    },
  } as const;
}

/** The live same-origin endpoint edge. */
export const marketingApi = createMarketingApi(integrationFetch, slowIntegrationFetch);
