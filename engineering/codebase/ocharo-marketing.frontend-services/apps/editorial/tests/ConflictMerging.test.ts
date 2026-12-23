import { describe, expect, it } from 'vitest';

import type { ArticleInput, ArticleSection, SiteSettings, TopicDocument } from '../src/domain/blog/BlogModels';
import { emptyArticle } from '../src/domain/blog/BlogRules';
import { ConflictExtensions } from '../src/domain/blog/ConflictExtensions';
import { topic } from './helpers/EditorialPage';

const section = (heading: string, text = `${heading} text`, changes: Partial<ArticleSection> = {}): ArticleSection => ({
  heading,
  paragraphs: [text],
  list: null,
  sourceIndexes: null,
  ...changes,
});
const source = (label: string) => ({ label, url: `https://example.test/${label}`, supports: null });
const story = (changes: Partial<ArticleInput> = {}): ArticleInput => ({
  ...emptyArticle('cloth'),
  title: 'Clothes',
  sections: [section('Drawer'), section('Chapan'), section('Mending')],
  ...changes,
});
/** Merges two edits of one story. */
const mergeStory = (mine: Partial<ArticleInput>, theirs: Partial<ArticleInput>, base: Partial<ArticleInput> = {}) =>
  ConflictExtensions.mergeStory(story(base), story({ ...base, ...mine }), story({ ...base, ...theirs }));
const texts = (input: ArticleInput) => input.sections.map(({ heading, paragraphs }) => [heading, ...paragraphs]);

describe('two edits of one topic', () => {
  const uz = { name: 'Mato', short: 'Mato', description: 'Matolar' };
  const base = topic('cloth', 4, { translations: { uz } });

  it('keeps my Uzbek name and their Russian texts', () => {
    const ru = { name: 'Ткани', short: 'Ткани', description: 'О тканях' };
    const mine: TopicDocument = { ...base, translations: { uz: { ...uz, name: 'Gazlama' } } };
    const theirs = { ...base, revision: 5, translations: { uz: { ...uz, short: 'Matolar' }, ru } };
    expect(ConflictExtensions.mergeTopic(base, mine, theirs)).toEqual({
      value: { ...base, revision: 5, translations: { uz: { ...uz, name: 'Gazlama', short: 'Matolar' }, ru } },
      overlaps: [],
      doubles: [],
    });
  });

  it('keeps both first translations and names the field both wrote', () => {
    const none = { ...base, translations: null };
    const mine = { ...none, translations: { uz }, name: 'Mine' };
    const theirs = { ...none, translations: { uz: { ...uz, name: 'Boshqa' } }, name: 'Theirs' };
    const merged = ConflictExtensions.mergeTopic(none, mine, theirs);
    expect(merged.value).toMatchObject({ name: 'Mine', translations: { uz } });
    expect(merged.overlaps).toEqual(['name', 'Uzbek name']);
  });
});

describe('two edits of one story', () => {
  it('keeps my first section and their third', () => {
    const merged = mergeStory(
      { sections: [section('Drawer', 'Mine'), section('Chapan'), section('Mending')] },
      { sections: [section('Drawer'), section('Chapan'), section('Mending', 'Theirs')] },
    );
    expect(texts(merged.value)).toEqual([
      ['Drawer', 'Mine'],
      ['Chapan', 'Chapan text'],
      ['Mending', 'Theirs'],
    ]);
    expect(merged.overlaps).toEqual([]);
  });

  it('keeps mine where both changed one text, and names the section', () => {
    const merged = mergeStory(
      { sections: [section('Drawer', 'Mine'), section('Chapan'), section('Mending')] },
      { sections: [section('Drawer', 'Theirs', { list: ['Needle'] }), section('Chapan'), section('Mending')] },
    );
    expect(merged.value.sections[0]).toMatchObject({ paragraphs: ['Mine'], list: ['Needle'] });
    expect(merged.overlaps).toEqual(['section “Drawer”']);
  });

  it('keeps sections both added, and my move', () => {
    const merged = mergeStory(
      { sections: [section('Chapan'), section('Drawer'), section('Mending'), section('Mine')] },
      { sections: [section('Drawer'), section('Chapan', 'Theirs'), section('Mending'), section('Theirs')] },
    );
    expect(merged.value.sections.map(({ heading }) => heading).slice(0, 3)).toEqual(['Chapan', 'Drawer', 'Mending']);
    expect(merged.value.sections.map(({ heading }) => heading)).toEqual(expect.arrayContaining(['Mine', 'Theirs']));
    expect(merged.value.sections[0]!.paragraphs).toEqual(['Theirs']);
    expect(merged.overlaps).toEqual([]);
  });

  it('drops a section one side deleted, and names it when the other changed it', () => {
    const without = [section('Drawer'), section('Mending')];
    const quiet = mergeStory({ sections: without }, { title: 'Theirs' });
    expect(quiet).toMatchObject({ value: { title: 'Theirs', sections: without }, overlaps: [] });

    const changed = [section('Drawer'), section('Chapan', 'Changed'), section('Mending')];
    expect(mergeStory({ sections: without }, { sections: changed })).toMatchObject({
      value: { sections: without },
      overlaps: ['section “Chapan”'],
    });
    expect(mergeStory({ sections: changed }, { sections: without })).toMatchObject({
      value: { sections: changed },
      overlaps: ['section “Chapan”'],
    });
  });

  it('keeps every citation on its own source', () => {
    const cited = [section('Drawer', 'x', { sourceIndexes: [1] }), section('Chapan', 'y', { sourceIndexes: [0, 1] })];
    const base = { sources: [source('Museum'), source('Book')], sections: cited };
    // I removed the museum, as the editor does; they cite a new archive in the second section.
    const mine = {
      sources: [source('Book')],
      sections: [section('Drawer', 'x', { sourceIndexes: [0] }), section('Chapan', 'y', { sourceIndexes: [0] })],
    };
    const theirs = {
      sources: [...base.sources, source('Archive')],
      sections: [cited[0]!, section('Chapan', 'y', { sourceIndexes: [0, 1, 2] })],
    };
    const { value } = mergeStory(mine, theirs, base);
    expect(value.sources.map(({ label }) => label)).toEqual(['Book', 'Archive']);
    expect(value.sections.map(({ sourceIndexes }) => sourceIndexes)).toEqual([[0], [0, 1]]);
  });

  it('merges tags one by one and an object record field by field', () => {
    const record = {
      objectId: '1',
      collection: 'Museum',
      place: 'Bukhara',
      period: '1900',
      materials: 'Silk',
      technique: 'Ikat',
      dimensions: null,
      maker: null,
      attributionNote: null,
    };
    const merged = mergeStory(
      { places: ['Bukhara', 'Khiva'], textile: { ...record, period: '1910' } },
      { places: ['Samarkand', 'Bukhara', 'Nurata'], textile: { ...record, maker: 'Unknown' } },
      { places: ['Bukhara', 'Samarkand'], textile: record },
    );
    expect([...merged.value.places!].sort()).toEqual(['Bukhara', 'Khiva', 'Nurata']);
    expect(merged.value.textile).toEqual({ ...record, period: '1910', maker: 'Unknown' });
    expect(merged.overlaps).toEqual([]);
  });

  it('never puts my credit on their picture', () => {
    const cover = (letter: string) => ({
      mediaSha256: letter.repeat(64),
      alt: letter,
      caption: letter,
      cardClass: null,
    });
    const credit = (name: string) => ({ kind: 'photograph', credit: name, rights: 'CC', sourceUrl: 'https://a.test/' });
    const base = { cover: cover('a'), imageProvenance: credit('A') };
    const mine = { cover: cover('a'), imageProvenance: credit('A, corrected') };
    const merged = mergeStory(mine, { cover: cover('b'), imageProvenance: credit('B') }, base);
    expect(merged).toMatchObject({ value: mine, overlaps: ['cover and image credit'] });
    expect(
      mergeStory({ title: 'Mine' }, { cover: cover('b'), imageProvenance: credit('B') }, base).value,
    ).toMatchObject({
      cover: cover('b'),
      imageProvenance: credit('B'),
    });
  });

  it('does not read my plain text as the formatting they turned on', () => {
    const merged = mergeStory(
      { sections: [section('Drawer', 'Plain **stars**')] },
      { sections: [section('Drawer', 'Formatted', { format: 'markdown' })] },
      { sections: [section('Drawer')] },
    );
    expect(merged.value.sections[0]!.format ?? 'plain').toBe('plain');
    expect(merged.overlaps).toEqual(['section “Drawer”']);
  });
});

describe('a section one person removed or replaced while the other rewrote it', () => {
  it('never puts my heading over the text of their new section', () => {
    const merged = mergeStory(
      { sections: [section('Drawer'), section('Chapan, renamed', 'Chapan text'), section('Mending')] },
      { sections: [section('Drawer'), section('Silk', 'About silk'), section('Mending')] },
    );
    expect(texts(merged.value)).toEqual(
      expect.arrayContaining([
        ['Chapan, renamed', 'Chapan text'],
        ['Silk', 'About silk'],
      ]),
    );
    expect(merged.value.sections).toHaveLength(4);
    expect(merged).toMatchObject({ overlaps: ['section “Chapan”'], doubles: ['section “Silk”'] });
  });

  it('keeps a citation on its source when the source was renamed beside a removal', () => {
    const base = {
      sources: [source('Museum'), source('Book')],
      sections: [section('Drawer', 'x', { sourceIndexes: [1] })],
    };
    const renamed = { ...source('Book'), label: 'The book, second edition' };
    const merged = mergeStory(
      { sources: [source('Book')], sections: [section('Drawer', 'x', { sourceIndexes: [0] })] },
      { sources: [source('Museum'), renamed] },
      base,
    );
    expect(merged.value.sources).toEqual([renamed]);
    expect(merged.value.sections[0]!.sourceIndexes).toEqual([0]);
    expect(merged.doubles).toEqual([]);
  });
});

describe('two edits of the site settings', () => {
  const link = (label: string, address = label) => ({ label, url: `https://${address.toLowerCase()}.test/` });
  const [instagram, telegram, tikTok] = [link('Instagram'), link('Telegram'), link('TikTok')];
  const settings = (...links: { label: string; url: string }[]) =>
    ({ title: 'Ocharo', links }) as unknown as SiteSettings;
  const renamed = link('Telegram channel', 'Telegram');

  it.each([
    ['both remove one link and they rename the other', [telegram], [renamed], [renamed], [], []],
    ['I rename a link and they remove the one before it', [instagram, renamed], [telegram], [renamed], [], []],
    [
      'I rename a link and they replace it',
      [instagram, renamed],
      [instagram, tikTok],
      [instagram, tikTok, renamed],
      ['footer link “Telegram”'],
      ['footer link “TikTok”'],
    ],
    [
      'I rename a link and they remove it',
      [instagram, renamed],
      [instagram],
      [instagram, renamed],
      ['footer link “Telegram”'],
      [],
    ],
    ['I remove every link and they add one', [], [instagram, telegram, tikTok], [tikTok], [], []],
  ])('never loses or mixes a link: %s', (_case, mine, theirs, links, overlaps, doubles) => {
    const merged = ConflictExtensions.mergeSettings(
      settings(instagram, telegram),
      settings(...mine),
      settings(...theirs),
    );
    const sorted = (items: readonly { label: string }[]) => [...items].sort((a, b) => a.label.localeCompare(b.label));
    expect(sorted(merged.value.links)).toEqual(sorted(links));
    expect([merged.overlaps, merged.doubles]).toEqual([overlaps, doubles]);
  });

  it('merges the footer links one by one', () => {
    const link = (label: string, url = `https://${label}.test`) => ({ label, url });
    const base = { title: 'Ocharo', links: [link('a'), link('b')] } as unknown as SiteSettings;
    const merged = ConflictExtensions.mergeSettings(
      base,
      { ...base, links: [link('a', 'https://mine.test'), link('b')] },
      { ...base, links: [link('a'), link('b', 'https://theirs.test'), link('c')] },
    );
    expect(merged.value.links).toEqual([link('a', 'https://mine.test'), link('b', 'https://theirs.test'), link('c')]);
    expect(merged.overlaps).toEqual([]);
  });
});

describe('what counts as edited', () => {
  it('reads a field typed into and emptied again as untouched', () => {
    const merged = mergeStory({ format: '', title: 'Mine' }, { format: 'Their format' });
    expect(merged.value).toMatchObject({ format: 'Their format', title: 'Mine' });
  });

  it('still lets me clear a text they left alone', () => {
    expect(mergeStory({ excerpt: '' }, { title: 'Theirs' }, { excerpt: 'Old' }).value.excerpt).toBe('');
  });
});
