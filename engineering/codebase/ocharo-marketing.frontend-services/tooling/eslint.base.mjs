import js from '@eslint/js';
import vue from 'eslint-plugin-vue';
import globals from 'globals';
import tseslint from 'typescript-eslint';

/** Refuses imports of the named folders. */
export function disallow(folders) {
  return ['error', { patterns: folders.flatMap((folder) => [`**/${folder}`, `**/${folder}/**`]) }];
}

/** @internal The session's fetch named on import, on a namespace or in a destructuring. */
const SessionFetch = ['ImportSpecifier[imported', 'MemberExpression[property', 'ObjectPattern > Property[key']
  .map((place) => `${place}.name=/^(integration|slowIntegration)Fetch$/]`)
  .join(', ');

/** The rules every Vue project of the workspace follows. */
export const vueRules = [
  { ignores: ['dist/**', 'node_modules/**', 'coverage/**'] },
  js.configs.recommended,
  ...tseslint.configs.recommended,
  ...vue.configs['flat/recommended'],
  {
    files: ['**/*.{ts,vue}'],
    languageOptions: { globals: globals.browser, parserOptions: { parser: tseslint.parser } },
    rules: {
      // Prettier owns formatting; eslint-plugin-vue keeps the correctness rules.
      'vue/first-attribute-linebreak': 'off',
      'vue/html-closing-bracket-newline': 'off',
      'vue/html-indent': 'off',
      'vue/html-self-closing': 'off',
      'vue/max-attributes-per-line': 'off',
      'vue/multiline-html-element-content-newline': 'off',
      'vue/singleline-html-element-content-newline': 'off',
    },
  },
  { files: ['*.mjs', '*config.ts'], languageOptions: { globals: globals.node } },
];

/** The rules of an app, whose layers import only downwards. */
export const appRules = [
  ...vueRules,
  {
    files: ['src/domain/**/*.ts'],
    rules: { 'no-restricted-imports': disallow(['bootstrap', 'application', 'integration', 'presentation']) },
  },
  {
    files: ['src/integration/**/*.ts'],
    rules: { 'no-restricted-imports': disallow(['bootstrap', 'application', 'presentation']) },
  },
  {
    files: ['src/application/**/*.ts'],
    rules: { 'no-restricted-imports': disallow(['bootstrap', 'presentation']) },
  },
  {
    files: ['src/presentation/**/*.{ts,vue}'],
    rules: {
      'no-restricted-imports': disallow(['bootstrap', 'integration']),
      // The session's fetch comes from a package, so the folder rule above cannot see it.
      'no-restricted-syntax': [
        'error',
        { selector: SessionFetch, message: 'Presentation never fetches: use `integration/`.' },
      ],
    },
  },
];
