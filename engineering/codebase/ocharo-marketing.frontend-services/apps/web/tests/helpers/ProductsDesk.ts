import { flushPromises, mount, type DOMWrapper, type VueWrapper } from '@vue/test-utils';
import { h, ref, shallowRef } from 'vue';
import { createMemoryHistory, createRouter, RouterView } from 'vue-router';
import { vi } from 'vitest';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';
import { requestFailureMessage } from '@ocharomarketing/connect/RequestFeedback';

import { MarketingWorkspaceKey, type MarketingWorkspace } from '../../src/application/common';
import { assetsApi } from '../../src/integration/assets';
import type {
  AssetModel,
  GenerationJobModel,
  ProductModel,
  SourceAnalysisModel,
  WorkspaceModel,
} from '../../src/domain/marketing';
import ConnectionsPage from '../../src/presentation/connections/ConnectionsPage.vue';
import ProductsPage from '../../src/presentation/products/ProductsPage.vue';

export function asset(index: number, overrides: Partial<AssetModel> = {}): AssetModel {
  return {
    id: `asset-${index}`,
    fileName: `photo-${index}.png`,
    contentType: 'image/png',
    byteLength: 2048,
    sha256: `hash-${index}`,
    provenance: `Shoot ${index}`,
    url: `/api/marketing/assets/asset-${index}`,
    role: 'front',
    ...overrides,
  };
}

export function product(index: number, overrides: Partial<ProductModel> = {}): ProductModel {
  return {
    id: `product-${index}`,
    name: `Nimcha ${index}`,
    category: 'Nimcha',
    material: 'Synthetic',
    description: '',
    heroAssetId: 'asset-0',
    assetIds: ['asset-0'],
    sizes: ['S'],
    price: null,
    currency: 'UZS',
    reviewStatus: 'pending',
    sourceRevision: 'test',
    issues: [],
    ...overrides,
  };
}

export function job(index: number, overrides: Partial<GenerationJobModel> = {}): GenerationJobModel {
  return {
    id: `job-${index}`,
    kind: 'image',
    provider: 'gemini',
    prompt: `Prompt of job ${index}`,
    productId: 'product-0',
    status: 'completed',
    createdAt: new Date(Date.UTC(2026, 8, 1, 0, 0, 60 - index)).toISOString(),
    outputAssetIds: [],
    message: null,
    ...overrides,
  };
}

export function analysis(id: string, overrides: Partial<SourceAnalysisModel> = {}): SourceAnalysisModel {
  return {
    id,
    revision: 2,
    status: 'ready',
    provider: 'openai',
    model: 'test-model',
    locale: 'en',
    prompt: '',
    sources: [{ assetId: 'asset-0', sha256: 'hash-0', fileName: `${id}.png`, provenance: 'Test source' }],
    suggestedText: `Suggestion ${id}`,
    reviewedText: null,
    message: 'Suggestions require review.',
    createdAt: '2026-09-01T00:00:00Z',
    updatedAt: '2026-09-01T00:00:00Z',
    reviewedAt: null,
    ...overrides,
  };
}

export function workspace(overrides: Partial<WorkspaceModel> = {}): WorkspaceModel {
  return {
    brand: { name: 'Ocharo', timezone: 'Asia/Tashkent', handle: null },
    products: [product(0)],
    assets: [asset(0)],
    presets: [],
    drafts: [],
    schedules: [],
    connections: [
      {
        id: 'openai',
        name: 'OpenAI',
        kind: 'image',
        status: 'configured',
        capabilities: [],
        setupHint: 'Server settings.',
        documentationUrl: 'https://example.test/openai',
      },
    ],
    metrics: [],
    generationJobs: [],
    coverage: { draftsUpdatedAfter: null, schedulesAfter: null },
    ...overrides,
  };
}

/** Explicit ports let tests drive the pages without network or paid calls. */
export function productsDesk(source: WorkspaceModel = workspace()) {
  return {
    workspace: shallowRef(source),
    busy: ref<string | null>(null),
    error: ref<string | null>(null),
    notice: ref<string | null>(null),
    loading: ref(false),
    reviewedCopy: shallowRef(null),
    navigate: vi.fn(),
    refresh: vi.fn(),
    execute: vi.fn(async (_: string, operation: () => Promise<unknown>) => operation()),
    failureMessage: requestFailureMessage,
    writeFailureMessage: requestFailureMessage,
    getSourceAnalyses: vi.fn<MarketingWorkspace['getSourceAnalyses']>(async () => ResultExtensions.ok([])),
    analyzeSources: vi.fn<MarketingWorkspace['analyzeSources']>(),
    reviewSourceAnalysis: vi.fn<MarketingWorkspace['reviewSourceAnalysis']>(),
    generate: vi.fn<MarketingWorkspace['generate']>(async () => ResultExtensions.ok(job(0, { status: 'queued' }))),
    upload: vi.fn<MarketingWorkspace['upload']>(),
    scan: vi.fn(),
    syncCatalogue: vi.fn(),
    verifyConnection: vi.fn(),
  };
}

const mounted: VueWrapper[] = [];

/** Answers the image library from what the desk's workspace holds, the newest image first, by file name. */
export function stubLibrary(desk: ReturnType<typeof productsDesk>) {
  return vi.spyOn(assetsApi, 'getAssetPage').mockImplementation(async (request) => {
    const { pageNumber, pageSize, isArchived = false, searchText = '' } = request;
    const found = (desk.workspace.value?.assets ?? [])
      .filter((item) => Boolean(item.archivedAt) === isArchived)
      .filter((item) => item.fileName.toLowerCase().includes(searchText.toLowerCase()))
      .reverse();
    const items = found.slice((pageNumber - 1) * pageSize, pageNumber * pageSize);
    return ResultExtensions.ok({ items, pageNumber, pageSize, totalCount: found.length });
  });
}

/** Mounts one page on its real route, so leaving it goes through the router. */
export async function openPage(path: '/products' | '/connections', desk: ReturnType<typeof productsDesk>) {
  stubLibrary(desk);
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/products', component: ProductsPage },
      { path: '/connections', component: ConnectionsPage },
      { path: '/posts/new', component: { render: () => h('p', 'New post') } },
    ],
  });
  await router.push(path);
  const wrapper = mount(RouterView, {
    global: { plugins: [router], provide: { [MarketingWorkspaceKey as symbol]: desk } },
    attachTo: document.body,
  });
  mounted.push(wrapper);
  await flushPromises();
  return { wrapper, router };
}

export function closePages(): void {
  mounted.splice(0).forEach((wrapper) => wrapper.unmount());
  document.body.innerHTML = '';
}

/** Finds the first button or summary whose text carries `label`. */
export function button(wrapper: VueWrapper, label: string): DOMWrapper<HTMLButtonElement> {
  const found = wrapper.findAll('button').find((item) => item.text().includes(label));
  if (!found) throw new Error(`No button "${label}"`);
  return found as DOMWrapper<HTMLButtonElement>;
}

export function hasButton(wrapper: VueWrapper, label: string): boolean {
  return wrapper.findAll('button').some((item) => item.text().trim() === label);
}

export async function press(wrapper: VueWrapper, label: string): Promise<void> {
  await button(wrapper, label).trigger('click');
  await flushPromises();
}

export const question = () => document.querySelector<HTMLElement>('[role="alertdialog"]');

/** Answers the open unsaved-text question. */
export async function answer(label: 'Continue editing' | 'Leave without saving'): Promise<void> {
  const choice = [...(question()?.querySelectorAll('button') ?? [])].find((item) => item.textContent?.trim() === label);
  if (!choice) throw new Error('No question is open');
  choice.click();
  await flushPromises();
  await vi.waitFor(() => {
    if (question()) throw new Error('The question is still open');
  });
}
