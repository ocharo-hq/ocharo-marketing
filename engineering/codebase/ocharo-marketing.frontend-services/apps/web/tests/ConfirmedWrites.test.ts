import { afterEach, describe, expect, it, vi } from 'vitest';
import { ResultExtensions } from '@wod-sdk-beta/fe/foundation/results';
import { ApiFailureFactory } from '@wod-sdk-beta/fe/foundation/http';
import { createMarketingWorkspace } from '../src/application/common/UseMarketingWorkspace';
import { marketingApi } from '../src/integration/common';
import type { DraftModel, GenerationJobModel, GenerationJobStatus, WorkspaceModel } from '../src/domain/marketing';
function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((settle) => {
    resolve = settle;
  });
  return { promise, resolve };
}
const projection = (title: string) =>
  ({ drafts: [{ id: 'draft', title }], generationJobs: [], schedules: [] }) as unknown as WorkspaceModel;
const waiting = (jobs: readonly [id: string, status: string][], title = 'Before') =>
  ({
    ...projection(title),
    generationJobs: jobs.map(([id, status]) => ({ id, status }) as GenerationJobModel),
  }) as WorkspaceModel;
afterEach(() => vi.restoreAllMocks());
describe('marketing acknowledged writes and read projections', () => {
  it('keeps the workspace unchanged before acknowledgement, skeletons only the follow-up read, and fills from GET', async () => {
    const desk = createMarketingWorkspace(vi.fn());
    const original = projection('Before'),
      current = projection('Independent GET');
    const get = vi.spyOn(marketingApi, 'getWorkspace').mockResolvedValueOnce(ResultExtensions.ok(original));
    await desk.refresh();
    const write = deferred<ReturnType<typeof ResultExtensions.ok<DraftModel>>>(),
      read = deferred<ReturnType<typeof ResultExtensions.ok<WorkspaceModel>>>();
    vi.spyOn(marketingApi, 'approveDraft').mockReturnValue(write.promise);
    get.mockReturnValueOnce(read.promise);
    const pending = desk.approveDraft('draft', 1);
    expect(desk.loading.value).toBe(false);
    expect(desk.workspace.value).toEqual(original);
    expect(get).toHaveBeenCalledTimes(1);
    write.resolve(ResultExtensions.ok({ id: 'draft', title: 'Mutation payload' } as DraftModel));
    await Promise.resolve();
    await Promise.resolve();
    expect(get).toHaveBeenCalledTimes(2);
    expect(desk.loading.value).toBe(true);
    expect(desk.workspace.value).toEqual(original);
    read.resolve(ResultExtensions.ok(current));
    const receipt = await pending;
    expect(receipt.ok).toBe(true);
    expect(desk.workspace.value).toEqual(current);
    expect(desk.loading.value).toBe(false);
  });
  it('preserves the original workspace and confirmed receipt when the follow-up GET rejects', async () => {
    const desk = createMarketingWorkspace(vi.fn()),
      original = projection('Before');
    const get = vi.spyOn(marketingApi, 'getWorkspace').mockResolvedValueOnce(ResultExtensions.ok(original));
    await desk.refresh();
    vi.spyOn(marketingApi, 'approveDraft').mockResolvedValue(ResultExtensions.ok({ id: 'draft' } as DraftModel));
    get.mockRejectedValueOnce(Error('private transport failure'));
    const receipt = await desk.approveDraft('draft', 1);
    expect(receipt.ok).toBe(true);
    expect(desk.workspace.value).toEqual(original);
    expect(desk.loading.value).toBe(false);
    expect(desk.busy.value).toBeNull();
    expect(desk.error.value).toContain('Saved successfully');
    expect(desk.error.value).not.toContain('private');
  });
  it('does not refresh after a refused mutation and keeps the current grid', async () => {
    const desk = createMarketingWorkspace(vi.fn()),
      original = projection('Before');
    const get = vi.spyOn(marketingApi, 'getWorkspace').mockResolvedValue(ResultExtensions.ok(original));
    await desk.refresh();
    vi.spyOn(marketingApi, 'approveDraft').mockResolvedValue(
      ResultExtensions.fail(ApiFailureFactory.create('http', new Response(null, { status: 400 }))),
    );
    const receipt = await desk.approveDraft('draft', 1);
    expect(receipt.ok).toBe(false);
    expect(get).toHaveBeenCalledTimes(1);
    expect(desk.workspace.value).toEqual(original);
    expect(desk.loading.value).toBe(false);
  });
});

describe('marketing reads that overlap', () => {
  it('shows a save’s own reload although a poll started after it and answered first', async () => {
    const desk = createMarketingWorkspace(vi.fn());
    const get = vi.spyOn(marketingApi, 'getWorkspace').mockResolvedValueOnce(ResultExtensions.ok(projection('Before')));
    await desk.refresh();
    vi.spyOn(marketingApi, 'approveDraft').mockResolvedValue(ResultExtensions.ok({ id: 'draft' } as DraftModel));
    const reload = deferred<ReturnType<typeof ResultExtensions.ok<WorkspaceModel>>>();
    const poll = deferred<ReturnType<typeof ResultExtensions.ok<WorkspaceModel>>>();
    get.mockReturnValueOnce(reload.promise).mockReturnValueOnce(poll.promise);
    let isDone = false;
    const saved = desk.approveDraft('draft', 1).then((result) => {
      isDone = true;
      return result;
    });
    await vi.waitFor(() => expect(get).toHaveBeenCalledTimes(2));
    const polled = desk.refresh(true);
    reload.resolve(ResultExtensions.ok(projection('Reviewed')));
    expect((await saved).ok).toBe(true);
    expect(isDone).toBe(true);
    expect(desk.workspace.value!.drafts[0]!.title).toBe('Reviewed');
    expect(desk.loading.value).toBe(false);
    poll.resolve(ResultExtensions.ok(projection('Later poll')));
    await polled;
    expect(desk.workspace.value!.drafts[0]!.title).toBe('Later poll');
  });

  it('never puts an older answer over a newer one', async () => {
    const desk = createMarketingWorkspace(vi.fn());
    const slow = deferred<ReturnType<typeof ResultExtensions.ok<WorkspaceModel>>>();
    vi.spyOn(marketingApi, 'getWorkspace')
      .mockReturnValueOnce(slow.promise)
      .mockResolvedValueOnce(ResultExtensions.ok(projection('New')));
    const first = desk.refresh();
    await desk.refresh(true);
    slow.resolve(ResultExtensions.ok(projection('Old')));
    await first;
    expect(desk.workspace.value!.drafts[0]!.title).toBe('New');
    expect(desk.loading.value).toBe(false);
  });
});

describe('waiting for jobs', () => {
  async function waitFor(jobs: readonly [id: string, status: string][]) {
    const desk = createMarketingWorkspace(vi.fn());
    const get = vi.spyOn(marketingApi, 'getWorkspace').mockResolvedValue(ResultExtensions.ok(waiting(jobs)));
    await desk.refresh();
    return { desk, get, poll: vi.spyOn(marketingApi, 'getPendingJobs') };
  }
  const pending = (jobs: readonly [id: string, status: GenerationJobStatus][]) =>
    ResultExtensions.ok(
      jobs.map(([id, status]) => ({ id, status, kind: 'card' as const, createdAt: '2026-10-01T00:00:00Z' })),
    );

  it('reads only the unfinished jobs while they run', async () => {
    const { desk, get, poll } = await waitFor([['card', 'queued']]);
    poll.mockResolvedValue(pending([['card', 'running']]));
    await desk.pollJobs();
    expect(get).toHaveBeenCalledTimes(1);
    expect(desk.workspace.value!.generationJobs[0]!.status).toBe('running');
    expect(desk.pendingJobs.value).toBe(true);
  });

  it('reads the workspace again once a job left the list', async () => {
    const { desk, get, poll } = await waitFor([
      ['card', 'running'],
      ['image', 'queued'],
    ]);
    poll.mockResolvedValue(pending([['image', 'queued']]));
    get.mockResolvedValue(
      ResultExtensions.ok(
        waiting([
          ['card', 'completed'],
          ['image', 'queued'],
        ]),
      ),
    );
    await desk.pollJobs();
    expect(get).toHaveBeenCalledTimes(2);
    expect(desk.workspace.value!.generationJobs[0]!.status).toBe('completed');
  });

  it('asks nothing while no job waits, and stays quiet when a poll fails', async () => {
    const idle = await waitFor([['card', 'completed']]);
    await idle.desk.pollJobs();
    expect(idle.poll).not.toHaveBeenCalled();
    const busy = await waitFor([['card', 'queued']]);
    busy.poll.mockResolvedValue(ResultExtensions.fail(ApiFailureFactory.create('transport')));
    await busy.desk.pollJobs();
    expect(busy.desk.error.value).toBeNull();
    expect(busy.desk.pendingJobs.value).toBe(true);
  });

  it('reads the workspace after no request that leaves it as it is', async () => {
    const { desk, get } = await waitFor([]);
    vi.spyOn(marketingApi, 'assist').mockResolvedValue(
      ResultExtensions.ok({ text: 'A text', provider: 'test', model: 'test' }),
    );
    vi.spyOn(marketingApi, 'scan').mockResolvedValue(ResultExtensions.ok({ summary: '', suggestions: [], issues: [] }));
    expect((await desk.assist('', 'caption', 'uz')).ok).toBe(true);
    expect((await desk.scan('text')).ok).toBe(true);
    expect(get).toHaveBeenCalledTimes(1);
    expect(desk.busy.value).toBeNull();
  });
});
