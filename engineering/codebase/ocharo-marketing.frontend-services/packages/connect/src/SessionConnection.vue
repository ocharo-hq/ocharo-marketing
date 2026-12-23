<script setup lang="ts">
import { useUiLocale } from './UseUiLocale';
import { computed, onMounted, onUnmounted } from 'vue';
import {
  integrationSession as session,
  integrationError as error,
  refreshIntegration,
  integrationChecking,
  integrationIdentityChanged,
  integrationReturnPath,
  hasSignInError,
  signInUrl,
} from './session';

/** Says when the Ocharo session needs the operator, and reads it again while it is not known to have ended. */
defineOptions({ name: 'SessionConnection' });
/** @internal How often the session is read again (ms). */
const RefreshIntervalMs = 30_000;
const { t: ui } = useUiLocale();

/** The sign-in address that returns to the page where the session ended. */
const loginUrl = computed(() => signInUrl(integrationReturnPath.value ?? undefined));
const signedOut = computed(() => session.value !== null && !session.value.active);
const readOnly = computed(() => session.value?.active === true && !session.value.canEdit);
/** Whether a signed-in session could not be confirmed by its last read. */
const unconfirmed = computed(() => session.value?.active === true && error.value !== '');
/** The panel's heading. */
const heading = computed(() => {
  if (!session.value) return ui('Check your Ocharo connection');
  if (signedOut.value) return ui('Reconnect to Ocharo');
  return unconfirmed.value ? ui('Ocharo connection interrupted') : ui('Signed in to Ocharo');
});
/** Reads the session when the operator returns to this tab, such as from signing in elsewhere. */
function refreshOnFocus() {
  void refreshIntegration();
}
let timer: ReturnType<typeof setInterval> | undefined;
onMounted(() => {
  timer = setInterval(() => {
    if (!signedOut.value) void refreshIntegration();
  }, RefreshIntervalMs);
  window.addEventListener('focus', refreshOnFocus);
});
onUnmounted(() => {
  if (timer) clearInterval(timer);
  window.removeEventListener('focus', refreshOnFocus);
});
</script>
<template>
  <section
    v-if="!session || signedOut || readOnly || unconfirmed"
    :aria-label="ui('Ocharo connection')"
    class="session-connection"
    :class="{ disconnected: !session?.active }"
  >
    <div>
      <strong>{{ heading }}</strong>
      <p v-if="error" role="alert">{{ ui(error) }}</p>
      <p v-else-if="signedOut && hasSignInError()">
        {{ ui('Sign-in did not complete. Try again.') }}
      </p>
      <p v-else-if="signedOut">
        {{ ui('Use your Ocharo account across all apps.') }}
      </p>
      <p v-else-if="readOnly">{{ ui('You have read-only access.') }}</p>
      <p v-if="signedOut && !integrationIdentityChanged">
        {{ ui('Reconnection opens a new tab. Your unsaved edits stay here.') }}
      </p>
    </div>
    <a v-if="integrationIdentityChanged" href="" target="_blank" rel="noopener noreferrer">{{
      ui('Open app in a new tab')
    }}</a>
    <a v-else-if="signedOut" :href="loginUrl" target="_blank" rel="noopener noreferrer">{{
      ui('Sign in to Ocharo')
    }}</a>
    <button
      v-if="!readOnly || unconfirmed"
      type="button"
      :disabled="integrationChecking"
      :aria-busy="integrationChecking"
      @click="refreshIntegration"
    >
      {{ ui('Check connection') }}
    </button>
  </section>
</template>
<style scoped>
.session-connection {
  display: flex;
  align-items: center;
  gap: 1rem;
  flex-wrap: wrap;
  border: 1px solid var(--color-border, #cad8cf);
  background: var(--color-card, #f3f8f3);
  color: var(--color-foreground, #233d31);
  border-radius: 14px;
  padding: 1rem 1.25rem;
  margin-bottom: 1.5rem;
  font-size: 0.8rem;
}
.session-connection div {
  flex: 1;
  min-width: 200px;
}
.session-connection p {
  margin: 0.25rem 0 0;
  max-width: 70ch;
}
.session-connection a,
.session-connection button {
  text-decoration: underline;
  text-underline-offset: 3px;
  cursor: pointer;
}
.disconnected {
  border-color: var(--color-border, #d7b584);
}
</style>
