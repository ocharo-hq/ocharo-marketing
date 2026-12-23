import { computed, type ComputedRef, type Ref } from 'vue';
import { useRoute } from 'vue-router';

import { useRunningVersion } from '@wod-sdk-beta/fe/foundation/net';
import type { AppFrameProps } from '@wod-sdk-beta/fe/presentation/layout';

import { AppVersion, DevelopmentVersion } from './AppVersion';
import type { OcharoAppKey } from './OcharoApps';
import { useOcharoAppSwitcherItems } from './OcharoAppsConfig';
import { readRunningVersion } from './ServiceVersion';
import { useOcharoAccount, type OcharoAccountOptions } from './UseOcharoAccount';
import { useUiLocale } from './UseUiLocale';

/** Defines what an app tells the shared frame about itself. */
export interface OcharoFrameOptions extends OcharoAccountOptions {
  /** The key among the Ocharo apps; it names the stored sidebar choice. */
  readonly app: OcharoAppKey;
  /** The message keys above the open place, outermost first. */
  readonly trail: () => readonly string[];
}

/** Represents the shared frame's live state. */
export interface OcharoFrameControls {
  /** What every app binds to the SDK `AppFrame`. */
  readonly frameProps: ComputedRef<AppFrameProps>;
  /** The account menu's open state, the `v-model:account-open` target. */
  readonly accountOpen: Ref<boolean>;
}

/** Manages what the Ocharo apps' frames share: the app menu, the trail, the versions and the account menu. */
export function useOcharoFrame(options: OcharoFrameOptions): OcharoFrameControls {
  const { t } = useUiLocale();
  const route = useRoute();
  const apps = useOcharoAppSwitcherItems();
  const { account, accountOpen } = useOcharoAccount(options);
  // A development build has no release to compare with.
  const { version: runningVersion } = useRunningVersion(() =>
    AppVersion === DevelopmentVersion ? null : readRunningVersion(),
  );

  /** The trail and the open place, each label once. */
  const crumbs = computed(() => {
    const { label } = route.meta;
    return [...new Set([...options.trail(), ...(typeof label === 'string' ? [label] : [])])].map((key) => t(key));
  });

  const frameProps = computed<AppFrameProps>(() => ({
    version: AppVersion,
    runningVersion: runningVersion.value,
    // Without a destination there is no menu to open; the brand stands alone.
    ...(apps.value.length > 0 ? { apps: apps.value } : {}),
    currentApp: options.app,
    appLabel: t(options.label),
    appSubtitle: 'Ocharo',
    appSwitcher: {
      title: t('Ocharo apps'),
      sitesLabel: t('Public sites'),
      closeLabel: t('Close'),
      newTabLabel: t('(opens in a new tab)'),
      triggerLabel: t('Ocharo apps — {app}'),
    },
    crumbs: crumbs.value,
    trailLabel: t('You are here'),
    account: account.value,
    collapseStorageKey: `ocharo.${options.app}.sidebar-collapsed`,
  }));

  return { frameProps, accountOpen };
}
