import { describe, expect, it, vi } from 'vitest';
import { ApiFailureFactory, type ApiFailure } from '@wod-sdk-beta/fe/foundation/http';
import { ResultExtensions, type Result } from '@wod-sdk-beta/fe/foundation/results';

import { EditExtensions } from '../src/EditExtensions';
import { useVersionedEdit } from '../src/UseVersionedEdit';
import { useVersionedForm } from '../src/UseVersionedForm';

/** A stored plan; its form leaves the revision out. */
interface Plan {
  readonly revision: number;
  readonly content: { purpose: string; owner: string };
}

const plan = (revision: number, purpose = 'Stored', owner = 'Aziza'): Plan => ({
  revision,
  content: { purpose, owner },
});
const toForm = ({ content }: Plan) => content;
const refused = (status: number) =>
  ResultExtensions.fail(ApiFailureFactory.create('http', new Response(null, { status })));

const unanswered = () => ResultExtensions.fail(ApiFailureFactory.create('transport'));

/** One form over a stored plan another person can replace. */
function createForm(first = plan(1)) {
  const store = { current: first };
  const onRefused = vi.fn<(failure: ApiFailure) => void>();
  const read = vi.fn(async (): Promise<Result<Plan, ApiFailure>> => ResultExtensions.ok(store.current));
  const save = vi.fn(async (content: Plan['content'], stored: Plan): Promise<Result<Plan, ApiFailure>> => {
    if (stored.revision !== store.current.revision) return refused(409);
    store.current = { revision: stored.revision + 1, content };
    return ResultExtensions.ok(store.current);
  });
  const form = useVersionedForm<Plan['content'], Plan>({ toForm, read, save, onRefused });
  form.adopt(first);
  return { form, store, read, save, onRefused };
}

describe('the edits of one stored record', () => {
  it('never reach the stored version, and are gone once discarded', () => {
    const { form } = createForm();
    form.form.value!.purpose = 'Mine';
    expect(form.saved.value).toEqual(plan(1));
    expect(form.isDirty.value).toBe(true);
    form.discard();
    expect(form.form.value).toEqual({ purpose: 'Stored', owner: 'Aziza' });
    expect(form.isDirty.value).toBe(false);
  });

  it('are saved on the version they started from', async () => {
    const { form, save } = createForm(plan(4));
    form.form.value!.purpose = 'Mine';
    expect(await form.submit()).toBe(true);
    expect(save).toHaveBeenCalledExactlyOnceWith({ purpose: 'Mine', owner: 'Aziza' }, plan(4));
    expect(form.saved.value?.revision).toBe(5);
    expect(form.isDirty.value).toBe(false);
  });

  it('keeps text typed while a save runs', async () => {
    const { form } = createForm();
    form.form.value!.purpose = 'Mine';
    const saving = form.submit();
    expect(form.isSaving.value).toBe(true);
    form.form.value!.owner = 'Dilnoza';
    expect(await form.submit()).toBe(false);
    expect(await saving).toBe(true);
    expect(form.form.value).toEqual({ purpose: 'Mine', owner: 'Dilnoza' });
    expect(form.isDirty.value).toBe(true);
  });

  it('opens nothing again when the form was cleared while a save ran', async () => {
    const { form } = createForm();
    form.form.value!.purpose = 'Mine';
    const saving = form.submit();
    form.clear();
    await saving;
    expect(form.form.value).toBeNull();
  });
});

describe('a record someone else saved first', () => {
  /** Saves my purpose against the version `theirs` replaced. */
  async function meetConflict(theirs: Plan) {
    const opened = createForm();
    opened.form.form.value!.purpose = 'Mine';
    opened.store.current = theirs;
    expect(await opened.form.submit()).toBe(false);
    return opened;
  }

  it('waits beside the edits and names both sides of the choice', async () => {
    const { form, onRefused } = await meetConflict(plan(7, 'Theirs', 'Dilnoza'));
    expect(form.form.value!.purpose).toBe('Mine');
    expect(form.conflict.value).toEqual(plan(7, 'Theirs', 'Dilnoza'));
    expect(form.conflictFields.value).toEqual(['purpose', 'owner']);
    expect(form.overlaps.value).toEqual(['purpose']);
    expect(onRefused).not.toHaveBeenCalled();
    expect(await form.submit()).toBe(false);
  });

  it('keeps mine on their revision, with what they changed elsewhere', async () => {
    const { form, store } = await meetConflict(plan(7, 'Theirs', 'Dilnoza'));
    expect(await form.keepMine()).toBe(true);
    expect(store.current).toEqual(plan(8, 'Mine', 'Dilnoza'));
    expect(form.conflict.value).toBeNull();
    expect(form.isDirty.value).toBe(false);
  });

  it('takes theirs and drops mine', async () => {
    const { form, save } = await meetConflict(plan(7, 'Theirs'));
    form.takeTheirs();
    expect(form.form.value!.purpose).toBe('Theirs');
    expect(form.isDirty.value).toBe(false);
    expect(save).toHaveBeenCalledOnce();
  });

  it('asks again when a third version meets Keep mine', async () => {
    const { form, store } = await meetConflict(plan(7, 'Theirs'));
    store.current = plan(9, 'Third');
    expect(await form.keepMine()).toBe(false);
    expect(form.conflict.value?.revision).toBe(9);
    expect(form.form.value!.purpose).toBe('Mine');
  });

  it('reports a refusal no newer version explains', async () => {
    const { form, save, read, onRefused } = createForm();
    form.form.value!.purpose = 'Mine';
    for (const [answer, current] of [
      [refused(503), ResultExtensions.ok(plan(1))],
      [refused(409), ResultExtensions.ok(plan(1))],
      [refused(409), refused(503)],
    ] as const) {
      onRefused.mockClear();
      save.mockResolvedValueOnce(answer);
      read.mockResolvedValueOnce(current);
      expect(await form.submit()).toBe(false);
      expect(onRefused).toHaveBeenCalledExactlyOnceWith(answer.ok ? undefined : answer.failure);
      expect(form.conflict.value).toBeNull();
      expect(form.form.value!.purpose).toBe('Mine');
    }
  });
});

describe('a version read again', () => {
  it('replaces an untouched form, waits beside edits, and never goes back', () => {
    const edit = useVersionedEdit<Plan['content'], Plan>({ toForm });
    edit.adopt(plan(3));
    expect(edit.receive(plan(2, 'Older'))).toBe(false);
    expect(edit.receive(plan(4, 'Newer'))).toBe(true);
    expect(edit.form.value!.purpose).toBe('Newer');
    edit.form.value!.purpose = 'Mine';
    expect(edit.receive(plan(5, 'Newest'))).toBe(true);
    expect(edit.form.value!.purpose).toBe('Mine');
    expect(edit.conflict.value?.revision).toBe(5);
    edit.discard();
    expect(edit.form.value!.purpose).toBe('Newest');
  });

  it('leaves a record that is not stored yet to its first save', () => {
    const edit = useVersionedEdit<Plan['content'], Plan>({ toForm });
    edit.start({ purpose: '', owner: '' });
    expect([edit.saved.value, edit.isDirty.value]).toEqual([null, false]);
    edit.form.value!.purpose = 'New';
    expect(edit.isDirty.value).toBe(true);
    edit.discard();
    expect(edit.form.value).toEqual({ purpose: '', owner: '' });
  });
});

describe('a save whose answer was lost', () => {
  /** Saves my purpose; the store takes it, and the answer never comes. */
  async function loseAnswer(answer = unanswered()) {
    const opened = createForm();
    opened.form.form.value!.purpose = 'Mine ';
    opened.save.mockImplementationOnce(async (content, stored) => {
      opened.store.current = plan(stored.revision + 1, content.purpose.trim(), content.owner);
      return answer;
    });
    expect(await opened.form.submit()).toBe(false);
    expect(opened.onRefused).toHaveBeenCalledOnce();
    opened.onRefused.mockClear();
    return opened;
  }

  it.each([
    ['nothing answered', unanswered()],
    ['a gateway answered 502', refused(502)],
  ])('is taken over by the next save: %s', async (_name, answer) => {
    const { form, store, onRefused } = await loseAnswer(answer);
    expect(await form.submit()).toBe(true);
    expect(store.current).toEqual(plan(2, 'Mine'));
    expect(form.saved.value).toEqual(plan(2, 'Mine'));
    expect([form.conflict.value, form.isDirty.value]).toEqual([null, false]);
    expect(onRefused).not.toHaveBeenCalled();
  });

  it('is what later text is saved on, without a question', async () => {
    const { form, store, save } = await loseAnswer();
    form.form.value!.purpose = 'Mine, longer';
    expect(await form.submit()).toBe(true);
    expect(save.mock.lastCall).toEqual([{ purpose: 'Mine, longer', owner: 'Aziza' }, plan(2, 'Mine')]);
    expect(store.current).toEqual(plan(3, 'Mine, longer'));
  });

  it('is not mistaken for theirs once someone else saved over it', async () => {
    const { form, store } = await loseAnswer();
    store.current = plan(3, 'Mine', 'Dilnoza');
    form.form.value!.purpose = 'Mine, longer';
    expect(await form.submit()).toBe(false);
    expect(form.conflict.value?.revision).toBe(3);
    expect(form.conflictFields.value).toEqual(['owner']);
    expect(form.overlaps.value).toEqual([]);
    expect(await form.keepMine()).toBe(true);
    expect(store.current).toEqual(plan(4, 'Mine, longer', 'Dilnoza'));
  });

  it('is no reason to take another person’s version for mine', async () => {
    const { form, store, save } = createForm();
    form.form.value!.purpose = 'Mine';
    save.mockResolvedValueOnce(unanswered());
    await form.submit();
    store.current = plan(2, 'Theirs');
    expect(await form.submit()).toBe(false);
    expect(form.overlaps.value).toEqual(['purpose']);
  });

  it('is no refused one: the same words saved by someone else stay theirs', async () => {
    const { form, store, save } = createForm();
    form.form.value!.purpose = 'Mine';
    save.mockResolvedValueOnce(refused(400));
    await form.submit();
    store.current = plan(2, 'Mine');
    form.form.value!.purpose = 'Mine, longer';
    expect(await form.submit()).toBe(false);
    expect(form.overlaps.value).toEqual(['purpose']);
  });

  it('is settled by a version read again, too', async () => {
    const { form, store } = await loseAnswer();
    expect(form.receive(store.current)).toBe(true);
    expect([form.conflict.value, form.isDirty.value]).toEqual([null, false]);
  });
});

describe('a save that meets something else', () => {
  it('is not sent while a choice is open, or while another runs', async () => {
    const { form, store, save } = createForm();
    form.form.value!.purpose = 'Mine';
    store.current = plan(7, 'Theirs');
    await form.submit();
    expect(await form.submit()).toBe(false);
    expect(save).toHaveBeenCalledOnce();

    form.takeTheirs();
    form.form.value!.purpose = 'Mine';
    const saving = form.submit();
    expect(await Promise.all([form.submit(), form.keepMine()])).toEqual([false, false]);
    expect(await saving).toBe(true);
    expect(save).toHaveBeenCalledTimes(2);
  });

  it('keeps the newer version that was read before its own answer came', async () => {
    const { form, save } = createForm();
    form.form.value!.purpose = 'Mine';
    const saving = form.submit();
    form.receive(plan(7, 'Theirs'));
    const keeping = form.keepMine();
    expect(await Promise.all([saving, keeping])).toEqual([true, false]);
    expect(save).toHaveBeenCalledOnce();
    expect([form.saved.value, form.isDirty.value]).toEqual([plan(7, 'Theirs'), false]);
  });

  it('asks about that newer version when more was typed meanwhile', async () => {
    const { form } = createForm();
    form.form.value!.purpose = 'Mine';
    const saving = form.submit();
    form.receive(plan(7, 'Theirs'));
    form.form.value!.purpose = 'Mine, longer';
    await saving;
    expect(form.conflict.value).toEqual(plan(7, 'Theirs'));
    expect(form.form.value!.purpose).toBe('Mine, longer');
  });

  it('leaves the record opened meanwhile alone', async () => {
    const { form, save } = createForm();
    let answer!: (result: Result<Plan, ApiFailure>) => void;
    save.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    form.form.value!.purpose = 'Mine';
    const saving = form.submit();
    form.adopt(plan(4, 'Another plan'));
    form.form.value!.owner = 'Dilnoza';
    answer(ResultExtensions.ok(plan(2, 'Mine')));
    expect(await saving).toBe(true);
    expect(form.saved.value).toEqual(plan(4, 'Another plan'));
    expect(form.form.value).toEqual({ purpose: 'Another plan', owner: 'Dilnoza' });
  });

  it('shows one choice and no refusal when a read met the other version first', async () => {
    const { form, store, save, onRefused } = createForm();
    form.form.value!.purpose = 'Mine';
    save.mockImplementationOnce(async () => {
      store.current = plan(2, 'Theirs');
      form.receive(store.current);
      return refused(409);
    });
    expect(await form.submit()).toBe(false);
    expect(form.conflict.value).toEqual(plan(2, 'Theirs'));
    expect(onRefused).not.toHaveBeenCalled();
  });
});

describe('two versions the merge is not sure about', () => {
  interface Site {
    readonly revision: number;
    readonly links: { label: string; url: string }[];
  }
  const site = (revision: number, ...links: Site['links']): Site => ({ revision, links });
  const [Telegram, TikTok] = [
    { label: 'Telegram', url: 'https://t.test' },
    { label: 'TikTok', url: 'https://k.test' },
  ];

  it('are laid on the page and not sent until a person saves them', async () => {
    let stored = site(1, Telegram);
    const save = vi.fn(async (edits: Site, from: Site): Promise<Result<Site, ApiFailure>> => {
      if (from.revision !== stored.revision) return refused(409);
      stored = { ...edits, revision: from.revision + 1 };
      return ResultExtensions.ok(stored);
    });
    const form = useVersionedForm<Site, Site>({
      toForm: (version) => version,
      merge: (base, mine, theirs) =>
        EditExtensions.mergeFields(base, mine, theirs, { lists: { links: { fields: ['label', 'url'] } } }),
      read: async () => ResultExtensions.ok(stored),
      save,
    });
    form.adopt(stored);
    form.form.value!.links[0]!.label = 'Write to us';
    stored = site(2, TikTok);
    await form.submit();
    expect(form.doubles.value).toEqual(['links']);

    expect(await form.keepMine()).toBe(false);
    expect(save).toHaveBeenCalledOnce();
    expect(form.form.value!.links).toEqual([{ ...Telegram, label: 'Write to us' }, TikTok]);
    expect([form.conflict.value, form.isDirty.value]).toEqual([null, true]);
    expect(await form.submit()).toBe(true);
    expect(stored.links).toHaveLength(2);
  });
});

describe('the first save of a new record', () => {
  /** A form over nothing stored; `isHeard` tells whether the first create's answer arrives. */
  function createNew(isHeard: boolean) {
    const rows: Plan[] = [];
    const onRefused = vi.fn<(failure: ApiFailure) => void>();
    const create = vi.fn(async (content: Plan['content']): Promise<Result<Plan, ApiFailure>> => {
      rows.push({ revision: 1, content });
      return isHeard || rows.length > 1 ? ResultExtensions.ok(rows.at(-1)!) : unanswered();
    });
    const recover = vi.fn(async (): Promise<Result<Plan | null, ApiFailure>> => ResultExtensions.ok(rows[0] ?? null));
    const save = vi.fn(async (content: Plan['content'], stored: Plan): Promise<Result<Plan, ApiFailure>> => {
      rows[0] = { revision: stored.revision + 1, content };
      return ResultExtensions.ok(rows[0]);
    });
    const read = async (): Promise<Result<Plan, ApiFailure>> => ResultExtensions.ok(rows[0]!);
    const form = useVersionedForm<Plan['content'], Plan>({ toForm, read, save, create, recover, onRefused });
    form.start({ purpose: '', owner: '' });
    form.form.value = { purpose: 'Mine', owner: 'Aziza' };
    return { form, rows, create, recover, save, onRefused };
  }

  it('stores it once', async () => {
    const { form, rows, recover } = createNew(true);
    expect(await form.submit()).toBe(true);
    expect([rows.length, form.saved.value?.revision, form.isDirty.value]).toEqual([1, 1, false]);
    expect(recover).not.toHaveBeenCalled();
  });

  it('takes over the record whose answer was lost instead of making another', async () => {
    const { form, rows, create, save } = createNew(false);
    expect(await form.submit()).toBe(false);
    expect(form.isDirty.value).toBe(true);
    expect(await form.submit()).toBe(true);
    expect([rows.length, form.isDirty.value]).toEqual([1, false]);
    expect(create).toHaveBeenCalledOnce();
    expect(save).not.toHaveBeenCalled();
  });

  it('saves what was typed since on that record', async () => {
    const { form, rows, save } = createNew(false);
    await form.submit();
    form.form.value!.owner = 'Dilnoza';
    expect(await form.submit()).toBe(true);
    expect(rows).toEqual([{ revision: 2, content: { purpose: 'Mine', owner: 'Dilnoza' } }]);
    expect(save).toHaveBeenCalledExactlyOnceWith({ purpose: 'Mine', owner: 'Dilnoza' }, expect.anything());
  });

  it('asks when someone else changed the same thing of it meanwhile', async () => {
    const { form, rows, save } = createNew(false);
    await form.submit();
    rows[0] = { revision: 2, content: { purpose: 'Theirs', owner: 'Aziza' } };
    form.form.value!.purpose = 'Mine, again';
    expect(await form.submit()).toBe(false);
    expect(form.overlaps.value).toEqual(['purpose']);
    expect(save).not.toHaveBeenCalled();
    expect(await form.keepMine()).toBe(true);
    expect(rows).toEqual([{ revision: 3, content: { purpose: 'Mine, again', owner: 'Aziza' } }]);
  });

  it('is sent again when nothing of it was stored, and waits while that cannot be told', async () => {
    const { form, rows, create, recover, onRefused } = createNew(false);
    await form.submit();
    rows.splice(0);
    recover.mockResolvedValueOnce(refused(503));
    expect(await form.submit()).toBe(false);
    expect(create).toHaveBeenCalledOnce();
    expect(onRefused).toHaveBeenCalledTimes(2);
    create.mockResolvedValueOnce(ResultExtensions.ok(plan(1, 'Mine')));
    expect(await form.submit()).toBe(true);
    expect(create).toHaveBeenCalledTimes(2);
  });

  it('reports a refusal and keeps the record new', async () => {
    const { form, create, onRefused } = createNew(true);
    create.mockResolvedValueOnce(refused(409));
    expect(await form.submit()).toBe(false);
    expect(onRefused).toHaveBeenCalledOnce();
    expect(form.saved.value).toBeNull();
  });
});
