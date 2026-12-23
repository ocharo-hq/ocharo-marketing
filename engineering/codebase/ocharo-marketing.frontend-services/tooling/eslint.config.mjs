import globals from 'globals';

import { vueRules } from './eslint.base.mjs';

export default [...vueRules, { languageOptions: { globals: globals.node } }];
