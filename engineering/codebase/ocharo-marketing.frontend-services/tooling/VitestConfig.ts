import vue from '@vitejs/plugin-vue';
import { defineConfig } from 'vitest/config';

/** Provides the unit-test setup every Vue project of the workspace runs with. */
export default defineConfig({
  plugins: [vue()],
  // The first test of a file also pays for compiling its lazy pages or starting ESLint.
  test: { environment: 'happy-dom', include: ['tests/**/*.test.ts'], restoreMocks: true, testTimeout: 20_000 },
});
