import { translateUi } from './UiMessages';

/** The one language every Ocharo app's interface speaks. */
export const InterfaceLocale = 'en';

/** @internal English with the day first. */
const FormatLocale = 'en-GB';
/** @internal The zone every operator time is shown in. */
const OperatorTimeZone = 'Asia/Tashkent';
/** @internal What stands for a date nobody set. */
const NoDate = '—';
/** @internal Each formatter once per option set; a list formats the same shape for every row. */
const dateFormats = new Map<string, Intl.DateTimeFormat>();
const numberFormat = new Intl.NumberFormat(FormatLocale);

/** @internal Reads the cached formatter for one option set. */
function dateFormat(options: Intl.DateTimeFormatOptions): Intl.DateTimeFormat {
  const key = JSON.stringify(options);
  let format = dateFormats.get(key);
  if (!format) {
    format = new Intl.DateTimeFormat(FormatLocale, options);
    dateFormats.set(key, format);
  }
  return format;
}

/** Provides access to the interface's wording and its date and number formats. */
export function useUiLocale() {
  /** Resolves an interface message and fills its `{name}` variables. */
  function t(source: string | number | null | undefined, variables?: Record<string, string | number>): string {
    return source == null ? '' : translateUi(String(source), variables);
  }

  /** Formats a date in Tashkent time: day and short month, unless `options` say more. */
  function formatDate(value: string | Date | null | undefined, options: Intl.DateTimeFormatOptions = {}): string {
    if (!value) return NoDate;
    const date = value instanceof Date ? value : new Date(value);
    if (!Number.isFinite(date.getTime())) return t('Date needs checking');
    return dateFormat({
      day: 'numeric',
      month: 'short',
      ...options,
      timeZone: OperatorTimeZone,
      hourCycle: 'h23',
    }).format(date);
  }

  /** Formats a date with its year, and its time unless `withTime` is `false`. */
  function formatWhen(value: string | Date | null | undefined, withTime = true): string {
    return formatDate(value, { year: 'numeric', ...(withTime ? { hour: '2-digit', minute: '2-digit' } : {}) });
  }

  /** Formats a whole or decimal number with its separators. */
  function formatNumber(value: number): string {
    return numberFormat.format(value);
  }

  return { t, formatDate, formatWhen, formatNumber };
}
