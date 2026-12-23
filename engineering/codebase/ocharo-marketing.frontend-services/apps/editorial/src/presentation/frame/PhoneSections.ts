import { ExternalLink } from 'lucide-vue-next';

import type { PhoneNavEntry } from '@ocharomarketing/connect/PhoneNav.vue';

import { EditorialSections, PublicSitePath } from '../../domain/shared/EditorialSections';
import { SectionIcons } from './ShellIcons';

/** The sections on the phone's bottom bar. */
export const PhoneBarSections: readonly PhoneNavEntry[] = EditorialSections.map(({ id, label, path }) => ({
  id,
  label,
  path,
  icon: SectionIcons[id],
}));

/** The destinations behind More. */
export const PhoneMoreSections: readonly PhoneNavEntry[] = [
  { id: 'public-site', label: 'Open site', path: PublicSitePath, icon: ExternalLink, isExternal: true },
];
