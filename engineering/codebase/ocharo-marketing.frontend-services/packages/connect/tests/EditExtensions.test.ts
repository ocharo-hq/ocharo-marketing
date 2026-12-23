import { describe, expect, it } from 'vitest';

import { EditExtensions, type MergePlan } from '../src/EditExtensions';

describe('what counts as a change', () => {
  it('reads a field typed into and emptied again as untouched', () => {
    expect(EditExtensions.isSame({ note: '' }, { note: null })).toBe(true);
    expect(EditExtensions.isSame({ texts: { uz: { name: '', short: '' } } }, { texts: null })).toBe(true);
    expect(EditExtensions.isSame({ rows: [{ heading: '' }] }, { rows: [] })).toBe(false);
    expect(EditExtensions.isSame({ isHidden: false }, { isHidden: true })).toBe(false);
    expect(EditExtensions.isSame({ count: 0 }, { count: null })).toBe(false);
  });

  it('reads outer spaces as nothing, because the APIs store a text without them', () => {
    expect(EditExtensions.isSame({ name: ' Cloth ' }, { name: 'Cloth' })).toBe(true);
    expect(EditExtensions.isSame({ name: 'Clo th' }, { name: 'Cloth' })).toBe(false);
  });

  it('names the fields that differ', () => {
    const from = { name: 'Cloth', note: null as string | null, tags: ['a'] };
    expect(EditExtensions.changedFields(from, { name: 'Yarn', note: '', tags: ['a'] })).toEqual(['name']);
    expect(EditExtensions.changedFields(from, { ...from, tags: ['a', 'b'] })).toEqual(['tags']);
  });

  it('copies a record away from its original', () => {
    const original = { tags: ['a'] };
    const copy = EditExtensions.copy(original);
    copy.tags.push('b');
    expect(original.tags).toEqual(['a']);
  });
});

describe('my edits over the version saved meanwhile', () => {
  const base = { name: 'Cloth', owner: 'Aziza', target: 3 };

  it('keeps mine, takes their other changes and names what both changed', () => {
    const mine = { ...base, name: 'Mine', target: 5 };
    const theirs = { ...base, name: 'Theirs', owner: 'Dilnoza' };
    expect(EditExtensions.mergeFields(base, mine, theirs)).toEqual({
      value: { name: 'Mine', owner: 'Dilnoza', target: 5 },
      overlaps: ['name'],
      doubles: [],
    });
  });

  it('finds no overlap where both made the same change', () => {
    const same = { ...base, name: 'Yarn' };
    expect(EditExtensions.mergeFields(base, same, { ...same, target: 9 })).toEqual({
      value: { ...same, target: 9 },
      overlaps: [],
      doubles: [],
    });
  });

  it('lays two edits of one named item over each other', () => {
    const plan: MergePlan = { lists: { slots: { id: 'id' }, days: 'value' } };
    const slot = (id: string, time: string, days: number[]) => ({ id, time, days });
    const slots = { slots: [slot('a', '19:00', [1, 3]), slot('b', '09:00', [2])] };
    const mine = { slots: [slot('a', '07:15', [1, 3, 5]), slot('b', '09:00', [2])] };
    const theirs = { slots: [slot('b', '09:00', [2]), slot('a', '19:00', [1, 3, 6])] };
    const { value, overlaps } = EditExtensions.mergeFields(slots, mine, theirs, plan);
    expect(value.slots.map(({ id }) => id)).toEqual(['b', 'a']);
    expect(value.slots[1]!.time).toBe('07:15');
    expect([...value.slots[1]!.days].sort()).toEqual([1, 3, 5, 6]);
    expect(overlaps).toEqual([]);
  });

  it('never splits fields that only make sense together', () => {
    const plan: MergePlan = { units: () => [['image', 'credit']] };
    const picture = { image: 'a', credit: 'A', title: 'Old' };
    const mine = { ...picture, credit: 'A, corrected' };
    const theirs = { image: 'b', credit: 'B', title: 'New' };
    expect(EditExtensions.mergeFields(picture, mine, theirs, plan)).toEqual({
      value: { ...mine, title: 'New' },
      overlaps: ['image'],
      doubles: [],
    });
  });
});
