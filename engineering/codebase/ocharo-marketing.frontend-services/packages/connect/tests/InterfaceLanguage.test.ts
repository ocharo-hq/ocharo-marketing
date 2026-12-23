import { afterEach, describe, expect, it, vi } from 'vitest';

import { FrameTranslations } from '../src/translations/FrameTranslations';
import { RetiredSources } from '../src/translations/RetiredSources';
import { UiTranslations } from '../src/translations/UiTranslations';
import { translateUi } from '../src/UiMessages';
import { useUiLocale } from '../src/UseUiLocale';

afterEach(() => localStorage.clear());

describe('interface language', () => {
  it('speaks English whatever language the browser or an earlier choice names', async () => {
    localStorage.setItem('ocharo.operator.locale', 'ru');
    vi.spyOn(navigator, 'language', 'get').mockReturnValue('uz-UZ');
    vi.resetModules();
    const { useUiLocale: freshLocale } = await import('../src/UseUiLocale');
    const { t, formatWhen } = freshLocale();
    expect(t('Drafts')).toBe('Drafts');
    expect(t('Ko‘rish')).toBe('View');
    expect(formatWhen('2026-10-01T10:00:00Z')).toBe('1 Oct 2026, 15:00');
  });

  it('fills variables, reads stored notices and leaves unknown text as it is', () => {
    const { t } = useUiLocale();
    expect(t('View {title}', { title: 'Title' })).toBe('View Title');
    expect(translateUi('“Title” bo‘limi saqlandi.')).toBe('Topic “Title” saved.');
    expect(translateUi('Xizmat 409 xato qaytardi.')).toBe('The service returned error 409.');
    expect(translateUi('A provider said this.')).toBe('A provider said this.');
    expect(t(null)).toBe('');
  });

  it.each(['constructor', 'toString', '__proto__', 'hasOwnProperty'])('leaves %s as it is', (text) => {
    expect(translateUi(text)).toBe(text);
  });

  it('keeps the ambiguous Uzbek verbs as the action their button takes', () => {
    expect(RetiredSources['Yuklash']).toBe('Upload');
    expect(RetiredSources['Ishga tushirish']).toBe('Launch');
    expect(RetiredSources['Rejalashtirish']).toBe('Schedule');
  });

  it('ships no English row no source names; those rows wait beside the tables', () => {
    expect(translateUi('Saqlash')).toBe('Saqlash');
    expect(RetiredSources['Saqlash']).toBe('Save');
    for (const source of Object.keys(RetiredSources)) expect(translateUi(source), source).toBe(source);
  });

  it('names Editorial in the app menu by its own key', () => {
    expect(translateUi('Apps menu: Editorial')).toBe('Editorial');
    expect(translateUi('Apps menu: Blog stories')).toBe('Blog stories');
  });
});

describe('Uzbek and Russian tables', () => {
  it('stay complete for the day the apps offer languages again', () => {
    expect(Object.keys(UiTranslations).length).toBeGreaterThan(700);
    for (const [source, texts] of Object.entries({ ...UiTranslations, ...FrameTranslations })) {
      expect(texts.uz, source).toBeTruthy();
      expect(texts.ru, source).toBeTruthy();
    }
  });

  it('are imported by no module an app loads', () => {
    const sources = import.meta.glob<string>(['../src/*.{ts,vue}'], { eager: true, query: '?raw', import: 'default' });
    expect(Object.keys(sources).length).toBeGreaterThan(15);
    for (const [file, source] of Object.entries(sources)) expect(source, file).not.toContain('translations/');
  });
});
