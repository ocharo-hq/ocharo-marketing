import type { PhoneNavEntry } from '@ocharomarketing/connect/PhoneNav.vue';

import { MarketingSections } from '../../domain/shared/MarketingSections';
import { SectionIcons } from './ShellIcons';

/** @internal Every section as the phone's navigation shows it. */
const entries = MarketingSections.map(({ id, label, path, onPhoneBar }) => ({
  onPhoneBar,
  entry: { id, label, path, icon: SectionIcons[id] } satisfies PhoneNavEntry,
}));

/** The sections on the phone's bottom bar. */
export const PhoneBarSections: readonly PhoneNavEntry[] = entries.filter((item) => item.onPhoneBar).map((i) => i.entry);

/** The sections behind More. */
export const PhoneMoreSections: readonly PhoneNavEntry[] = entries
  .filter((item) => !item.onPhoneBar)
  .map((item) => item.entry);
