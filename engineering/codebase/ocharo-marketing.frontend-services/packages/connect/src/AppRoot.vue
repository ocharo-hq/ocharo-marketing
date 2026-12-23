<script setup lang="ts">
import { RouterView } from 'vue-router';

import { provideLocale } from '@wod-sdk-beta/fe/foundation/i18n';
import { ColorModeProvider } from '@wod-sdk-beta/fe/foundation/primitives';
import { OverlayPosition } from '@wod-sdk-beta/fe/foundation/styles';
import { FeedbackToastHost } from '@wod-sdk-beta/fe/presentation/feedback';
import { RouteAnnouncer } from '@wod-sdk-beta/fe/router';

import { feedbackBus } from './Feedback';
import type { OcharoAppKey } from './OcharoApps';
import { SdkMessages } from './SdkMessages';
import { themeStorageKey } from './ThemeStorageKey';
import { InterfaceLocale } from './UseUiLocale';

/** Defines props for an app's root. */
interface AppRootProps {
  /** The key among the Ocharo apps; it names the stored colour mode. */
  readonly app: OcharoAppKey;
}

/** Composes the colour mode, the interface language, app feedback and the routed frame around every place. */
defineOptions({ name: 'AppRoot' });
const props = defineProps<AppRootProps>();
provideLocale(InterfaceLocale, SdkMessages);
</script>

<template>
  <ColorModeProvider :storage-key="themeStorageKey(props.app)">
    <RouterView />
    <!-- The corner holds each page's Save and the bottom its save bar; OcharoFrame.css keeps a phone's Save clear. -->
    <FeedbackToastHost :bus="feedbackBus" :position="OverlayPosition.TopCenter" />
    <RouteAnnouncer />
  </ColorModeProvider>
</template>
