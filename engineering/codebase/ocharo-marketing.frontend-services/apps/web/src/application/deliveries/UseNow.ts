import { onScopeDispose, readonly, ref, type Ref } from 'vue';

/** @internal How often the shown time moves (ms); a plan's state is told to the minute. */
const TickMs = 30_000;

/** Manages the current time (ms) for as long as the calling scope lives. */
export function useNow(): Readonly<Ref<number>> {
  const now = ref(Date.now());
  const timer = setInterval(() => (now.value = Date.now()), TickMs);
  onScopeDispose(() => clearInterval(timer));
  return readonly(now);
}
