import { describe, expect, it } from 'vitest';

import { EditExtensions, type MergePlan } from '../src/EditExtensions';

/** A posting slot, known by its id. */
const slot = (id: string, time: string) => ({ id, time });
/** A footer link, known by whatever a person did not rewrite. */
const link = (label: string, url: string) => ({ label, url: `https://${url}.test` });

/** One case of the table: what each person made of `base`, and what the merge says. */
interface Case<T> {
  readonly name: string;
  readonly base: readonly T[];
  readonly mine: readonly T[];
  readonly theirs: readonly T[];
  readonly items: readonly T[];
  readonly overlaps?: readonly string[];
  readonly doubles?: readonly string[];
}

const plan: MergePlan = {
  lists: { slots: { id: 'id' }, links: { fields: ['label', 'url'] }, tags: 'value' },
};

/** Merges one list the way a record holding it is merged, both ways the notes name an item. */
function merge(field: string, { base, mine, theirs }: Case<unknown>) {
  const { value, overlaps, doubles } = EditExtensions.merge(
    { [field]: base },
    { [field]: mine },
    { [field]: theirs },
    plan,
  );
  const named = (paths: typeof overlaps) => [...new Set(paths.map((path) => String(path[1] ?? path[0])))];
  return { items: value[field], overlaps: named(overlaps), doubles: named(doubles) };
}
function expectMerged(field: string, item: Case<unknown>) {
  expect(merge(field, item)).toEqual({
    items: item.items,
    overlaps: item.overlaps ?? [],
    doubles: item.doubles ?? [],
  });
}

const [Ig, Tg, Yt] = [link('Instagram', 'ig'), link('Telegram', 'tg'), link('YouTube', 'yt')];
const TgRenamed = { ...Tg, label: 'Write to us' };
const TgMoved = link('Telegram', 'tg-new');
const [Tt, Fb] = [link('TikTok', 'tt'), link('Facebook', 'fb')];

describe('a list whose items people can rewrite', () => {
  it.each<Case<ReturnType<typeof link>>>([
    {
      name: 'I rename one, they rename another',
      base: [Ig, Tg],
      mine: [Ig, TgRenamed],
      theirs: [{ ...Ig, label: 'Pictures' }, Tg],
      items: [{ ...Ig, label: 'Pictures' }, TgRenamed],
    },
    {
      name: 'both edit one item, each another field',
      base: [Ig, Tg],
      mine: [Ig, TgRenamed],
      theirs: [Ig, TgMoved],
      items: [Ig, { label: 'Write to us', url: TgMoved.url }],
    },
    {
      name: 'both edit one field of one item',
      base: [Ig, Tg],
      mine: [Ig, TgRenamed],
      theirs: [Ig, { ...Tg, label: 'Ask us' }],
      items: [Ig, TgRenamed],
      overlaps: ['Telegram'],
    },
    {
      name: 'I make two of one, they rename it: neither of mine is taken for it',
      base: [Ig, Tg],
      mine: [Ig, link('Telegram', 'tg-a'), link('Telegram', 'tg-b')],
      theirs: [Ig, { ...Tg, label: 'Ask us' }],
      items: [Ig, link('Telegram', 'tg-a'), link('Telegram', 'tg-b')],
      overlaps: ['Telegram'],
    },
    {
      name: 'I remove one, they rename another',
      base: [Ig, Tg],
      mine: [Tg],
      theirs: [Ig, TgRenamed],
      items: [TgRenamed],
    },
    {
      name: 'both remove one, they rename the other',
      base: [Ig, Tg],
      mine: [Tg],
      theirs: [TgRenamed],
      items: [TgRenamed],
    },
    {
      name: 'both remove one, I rename the other',
      base: [Ig, Tg],
      mine: [TgRenamed],
      theirs: [Tg],
      items: [TgRenamed],
    },
    {
      name: 'I remove one, they change it',
      base: [Ig, Tg],
      mine: [Ig],
      theirs: [Ig, TgRenamed],
      items: [Ig],
      overlaps: ['Telegram'],
    },
    {
      name: 'I change one, they remove it',
      base: [Ig, Tg],
      mine: [Ig, TgRenamed],
      theirs: [Ig],
      items: [Ig, TgRenamed],
      overlaps: ['Telegram'],
    },
    {
      name: 'I rename one, they put another in its place',
      base: [Ig, Tg],
      mine: [Ig, TgRenamed],
      theirs: [Ig, Tt],
      items: [Ig, TgRenamed, Tt],
      overlaps: ['Telegram'],
      doubles: ['TikTok'],
    },
    {
      name: 'I put another in its place, they rename it',
      base: [Ig, Tg],
      mine: [Ig, Tt],
      theirs: [Ig, TgRenamed],
      items: [Ig, Tt],
      overlaps: ['Telegram'],
    },
    {
      name: 'both put another in its place',
      base: [Ig, Tg],
      mine: [Ig, Tt],
      theirs: [Ig, Fb],
      items: [Ig, Tt, Fb],
      overlaps: ['Telegram'],
      doubles: ['Facebook'],
    },
    {
      name: 'I remove one, they put another in its place',
      base: [Ig, Tg],
      mine: [Ig],
      theirs: [Ig, Tt],
      items: [Ig, Tt],
      doubles: ['TikTok'],
    },
    {
      name: 'I leave one alone, they put another in its place',
      base: [Ig, Tg],
      mine: [{ ...Ig, label: 'Pictures' }, Tg],
      theirs: [Ig, Tt],
      items: [{ ...Ig, label: 'Pictures' }, Tt],
    },
    { name: 'both put the same in its place', base: [Ig, Tg], mine: [Ig, Tt], theirs: [Ig, Tt], items: [Ig, Tt] },
    { name: 'both add', base: [Ig], mine: [Ig, Tt], theirs: [Ig, Fb], items: [Ig, Tt, Fb] },
    { name: 'both add the same', base: [Ig], mine: [Ig, Tt], theirs: [Tt, Ig, Fb], items: [Tt, Ig, Fb] },
    {
      name: 'both add under one name',
      base: [Ig],
      mine: [Ig, Tt],
      theirs: [Ig, link('TikTok', 'tt-other')],
      items: [Ig, Tt, link('TikTok', 'tt-other')],
      doubles: ['TikTok'],
    },
    {
      name: 'I put another in the place of the first, they of the last',
      base: [Ig, Tg],
      mine: [Tt, Tg],
      theirs: [Ig, Fb],
      items: [Tt, Fb],
    },
    {
      name: 'I put another in the place of the last, they of the first',
      base: [Ig, Tg],
      mine: [Ig, Tt],
      theirs: [Fb, Tg],
      items: [Fb, Tt],
    },
    {
      name: 'I reorder, they edit',
      base: [Ig, Tg, Yt],
      mine: [Yt, Ig, Tg],
      theirs: [Ig, TgRenamed, Yt],
      items: [Yt, Ig, TgRenamed],
    },
    {
      name: 'they reorder, I edit and add',
      base: [Ig, Tg, Yt],
      mine: [Ig, TgRenamed, Tt, Yt],
      theirs: [Yt, Tg, Ig],
      items: [Yt, TgRenamed, Tt, Ig],
    },
    {
      name: 'both reorder alike',
      base: [Ig, Tg, Yt],
      mine: [Yt, Ig, Tg],
      theirs: [Yt, Ig, Tg, Fb],
      items: [Yt, Ig, Tg, Fb],
    },
    {
      name: 'both reorder differently',
      base: [Ig, Tg, Yt],
      mine: [Yt, Ig, Tg],
      theirs: [Tg, Ig, Yt],
      items: [Yt, Ig, Tg],
      overlaps: ['links'],
    },
    {
      name: 'I remove every item, they change one',
      base: [Ig, Tg],
      mine: [],
      theirs: [Ig, TgRenamed],
      items: [],
      overlaps: ['Telegram'],
    },
    { name: 'I remove every item, they add one', base: [Ig, Tg], mine: [], theirs: [Ig, Tg, Tt], items: [Tt] },
    {
      name: 'they remove every item, I change one',
      base: [Ig, Tg],
      mine: [Ig, TgRenamed],
      theirs: [],
      items: [TgRenamed],
      overlaps: ['Telegram'],
    },
    {
      name: 'one name stands twice, so it says nothing sure',
      base: [link('Shop', 'a'), link('Shop', 'b')],
      mine: [link('Shop', 'a'), link('Shop', 'mine')],
      theirs: [link('Shop', 'theirs'), link('Shop', 'b')],
      items: [link('Shop', 'theirs'), link('Shop', 'mine')],
    },
  ])('$name', (item) => expectMerged('links', item));
});

describe('a list whose items carry an id', () => {
  const [A, B, C] = [slot('a', '09:00'), slot('b', '12:00'), slot('c', '18:00')];
  it.each<Case<ReturnType<typeof slot>>>([
    {
      name: 'I remove one, they change it',
      base: [A, B],
      mine: [A],
      theirs: [A, slot('b', '13:00')],
      items: [A],
      overlaps: ['b'],
    },
    {
      name: 'I change one, they remove it and add another',
      base: [A, B],
      mine: [A, slot('b', '13:00')],
      theirs: [A, C],
      items: [A, slot('b', '13:00'), C],
      overlaps: ['b'],
    },
    {
      name: 'both change one',
      base: [A, B],
      mine: [A, slot('b', '13:00')],
      theirs: [A, slot('b', '14:00')],
      items: [A, slot('b', '13:00')],
      overlaps: ['b'],
    },
    {
      name: 'both add, one with the content of the other',
      base: [A],
      mine: [A, slot('m', '12:00')],
      theirs: [A, slot('t', '12:00')],
      items: [A, slot('m', '12:00'), slot('t', '12:00')],
    },
    {
      name: 'they hold an earlier state of the one I added',
      base: [A],
      mine: [A, slot('m', '13:00')],
      theirs: [A, slot('m', '12:00')],
      items: [A, slot('m', '13:00')],
      overlaps: ['m'],
    },
    {
      name: 'both reorder differently',
      base: [A, B, C],
      mine: [C, A, B],
      theirs: [B, A, C],
      items: [C, A, B],
      overlaps: ['slots'],
    },
    {
      name: 'I remove every item, they change one',
      base: [A, B],
      mine: [],
      theirs: [A, slot('b', '1:00')],
      items: [],
      overlaps: ['b'],
    },
    {
      name: 'the one I sent without an id came back stored',
      base: [A],
      mine: [A, slot('', '12:00')],
      theirs: [A, slot('t', '12:00')],
      items: [A, slot('t', '12:00')],
    },
    {
      name: 'I changed one after I sent it without an id',
      base: [A, slot('', '12:00')],
      mine: [A, slot('', '13:00')],
      theirs: [A, slot('t', '12:00')],
      items: [A, slot('t', '13:00')],
    },
    {
      name: 'I added one without an id, they added another',
      base: [A],
      mine: [A, slot('', '12:00')],
      theirs: [A, slot('t', '18:00')],
      items: [A, slot('', '12:00'), slot('t', '18:00')],
    },
  ])('$name', (item) => expectMerged('slots', item));
});

describe('a list of distinct values', () => {
  it.each<Case<string>>([
    {
      name: 'each removes and adds',
      base: ['a', 'b', 'c'],
      mine: ['b', 'c', 'm'],
      theirs: ['a', 'c', 't'],
      items: ['c', 'm', 't'],
    },
    { name: 'both add one value', base: ['a'], mine: ['a', 'x'], theirs: ['x', 'a', 't'], items: ['x', 'a', 't'] },
    { name: 'I remove every value, they add one', base: ['a', 'b'], mine: [], theirs: ['a', 'b', 't'], items: ['t'] },
    {
      name: 'both reorder',
      base: ['a', 'b', 'c'],
      mine: ['c', 'a', 'b'],
      theirs: ['b', 'a', 'c'],
      items: ['c', 'a', 'b'],
    },
  ])('$name', (item) => expectMerged('tags', item));
});

describe('a list nothing tells apart, such as a text’s paragraphs', () => {
  const base = ['One.', 'Two.', 'Three.'];
  it.each<Case<string>>([
    { name: 'only I change it', base, mine: ['One.', 'Mine.'], theirs: base, items: ['One.', 'Mine.'] },
    { name: 'only they change it', base, mine: base, theirs: ['Theirs.'], items: ['Theirs.'] },
    { name: 'both change it alike', base, mine: ['One.'], theirs: ['One.'], items: ['One.'] },
    {
      name: 'both change it: it is one text, and mine stays whole',
      base,
      mine: ['Mine.', 'Two.', 'Three.'],
      theirs: ['One.', 'Two.', 'Theirs.'],
      items: ['Mine.', 'Two.', 'Three.'],
      overlaps: ['paragraphs'],
    },
    { name: 'I remove it, they change it', base, mine: [], theirs: ['Theirs.'], items: [], overlaps: ['paragraphs'] },
  ])('$name', (item) => expectMerged('paragraphs', item));
});

describe('any two edits of a list', () => {
  let seed = 0;
  const random = () => (seed = (seed * 1103515245 + 12345) & 0x7fffffff) / 0x7fffffff;
  const below = (count: number) => Math.floor(random() * count);
  let count = 0;
  const word = (who: string) => `${who}${++count}`;
  const item = (who: string) => ({ heading: word(who), body: word(who) });
  type Item = ReturnType<typeof item>;

  /** Makes a few random edits, each new text marked with who wrote it. */
  function edit(items: readonly Item[], who: string): Item[] {
    const edited = items.map((entry) => ({ ...entry }));
    for (let left = 1 + below(3); left > 0; left--) {
      const at = below(edited.length);
      const act = below(5);
      if (act === 0 || !edited.length) edited.splice(below(edited.length + 1), 0, item(who));
      else if (act === 1) edited[at]!.heading = word(who);
      else if (act === 2) edited[at]!.body = word(who);
      else if (act === 3) edited.splice(at, 1);
      else edited.splice(below(edited.length), 0, edited.splice(at, 1)[0]!);
    }
    return edited;
  }
  const wordsOf = (items: readonly Item[]) => items.flatMap(({ heading, body }) => [heading, body]);

  it('loses nothing without saying so, and mixes no two items', () => {
    const sections: MergePlan = { lists: { items: { fields: ['heading', 'body'] } } };
    for (let run = 1; run <= 5000; run++) {
      seed = run * 7919;
      count = 0;
      const base = Array.from({ length: below(5) }, () => item('b'));
      const [mine, theirs] = [edit(base, 'm'), edit(base, 't')];
      const merged = EditExtensions.merge({ items: base }, { items: mine }, { items: theirs }, sections);
      const said = merged.overlaps.length + merged.doubles.length > 0;
      const [old, my, their, kept] = [base, mine, theirs, merged.value.items].map(wordsOf);
      const about = JSON.stringify({ base, mine, theirs, merged });

      expect(
        my!.filter((text) => !old!.includes(text) && !kept!.includes(text)),
        about,
      ).toEqual([]);
      if (!said) {
        const both = [...new Set([...my!, ...their!])];
        // What is new on either side is kept; what either side removed is gone.
        expect(new Set(kept), about).toEqual(
          new Set(both.filter((text) => !old!.includes(text) || (my!.includes(text) && their!.includes(text)))),
        );
        expect(new Set(kept).size, about).toBe(kept!.length);
      }
      for (const { heading, body } of merged.value.items) {
        const owners = [...base, ...mine, ...theirs].filter(
          (entry) => entry.heading === heading || entry.body === body,
        );
        const isWhole = owners.some((entry) => entry.heading === heading && entry.body === body);
        // A merged item takes each half from an edit of one and the same base item.
        const isOneItem = base.some(
          (entry) =>
            owners.some((owner) => owner.heading === heading && owner.body === entry.body) &&
            owners.some((owner) => owner.body === body && owner.heading === entry.heading),
        );
        expect(isWhole || isOneItem, about).toBe(true);
      }
    }
  });

  it('is exactly the one edit when the other side changed nothing', () => {
    const sections: MergePlan = { lists: { items: { fields: ['heading', 'body'] } } };
    for (let run = 1; run <= 500; run++) {
      seed = run * 104729;
      const base = Array.from({ length: below(5) }, () => item('b'));
      const edited = edit(base, 'm');
      for (const [mine, theirs] of [
        [edited, base],
        [base, edited],
      ] as const) {
        const merged = EditExtensions.merge({ items: base }, { items: mine }, { items: theirs }, sections);
        expect(merged).toEqual({ value: { items: edited }, overlaps: [], doubles: [] });
      }
    }
  });
});
