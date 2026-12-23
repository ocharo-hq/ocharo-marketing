import { disallow, vueRules } from '../../tooling/eslint.base.mjs';

export default [
  ...vueRules,
  { files: ['src/**/*.{ts,vue}'], rules: { 'no-restricted-imports': disallow(['apps', 'translations']) } },
];
