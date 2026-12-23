import { computed, ref, watch, type ComputedRef, type Ref } from 'vue';

import { NoticeTone } from '@wod-sdk-beta/fe/feedback';
import type { AppFrameAccount } from '@wod-sdk-beta/fe/presentation/layout';

import { AppVersion } from './AppVersion';
import { notifyFeedback } from './Feedback';
import { useServiceVersion } from './ServiceVersion';
import { integrationAccess, integrationAccount, integrationSigningOut, signOutIntegration } from './session';
import { unsavedWork } from './UnsavedWork';
import { useUiLocale } from './UseUiLocale';

/** Defines what an app tells the account menu about itself. */
export interface OcharoAccountOptions {
  /** The app's name beside its version, as an English message key. */
  readonly label: string;
  /** Whether work outside the registered editors holds sign-out, such as a running write. */
  readonly isBusy?: () => boolean;
}

/** Represents the account menu's live state. */
export interface OcharoAccountControls {
  /** Who is signed in, the versions, and sign-out while a session is active. */
  readonly account: ComputedRef<AppFrameAccount>;
  /** Whether the menu is open; opening it reads the API's version. */
  readonly accountOpen: Ref<boolean>;
}

/** Manages the account menu: the signed-in person, the versions and a sign-out unsaved work can hold. */
export function useOcharoAccount(options: OcharoAccountOptions): OcharoAccountControls {
  const { t } = useUiLocale();
  const { version: apiVersion, refresh: refreshApiVersion } = useServiceVersion();
  const accountOpen = ref(false);

  /** The lines that name the person: a name, else a contact, else that they are signed in. */
  const identity = computed(() => {
    const person = integrationAccount.value;
    if (!integrationAccess.value || !person) return {};
    const contact = person.email ?? person.phoneNumber;
    if (!person.name && !contact) return { description: t('Signed in to Ocharo'), onSignOut: signOut };
    return {
      ...(person.name ? { name: person.name } : {}),
      ...(contact && contact !== person.name ? { description: contact } : {}),
      ...(person.picture ? { avatarSrc: person.picture } : {}),
      onSignOut: signOut,
    };
  });

  const account = computed<AppFrameAccount>(() => {
    const [api = '', commit] = apiVersion.value.split('+');
    return {
      ...identity.value,
      versions: [
        { label: t(options.label), version: AppVersion },
        { label: 'API', version: t(api), ...(commit ? { commit } : {}) },
      ],
      isBusy: integrationSigningOut.value,
    };
  });

  // Reads the API's version as the menu opens.
  watch(accountOpen, (open) => {
    if (open) void refreshApiVersion();
  });

  /** Ends the session, unless unsaved or running work holds it. */
  async function signOut(): Promise<void> {
    if (unsavedWork.value || options.isBusy?.()) {
      notifyFeedback('Save or discard your unsaved changes before signing out.', 'identity:sign-out-held');
      return;
    }
    const result = await signOutIntegration();
    if (!result.ok && result.message) notifyFeedback(result.message, 'identity:sign-out', NoticeTone.Danger);
  }

  return { account, accountOpen };
}
