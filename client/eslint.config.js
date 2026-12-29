import tseslint from 'typescript-eslint';

// Which way the layers may lean: replay/ knows neither the screen nor the page, scene/ draws what replay/
// says, and ui/ sits on both. test/layers.test.ts holds the same rule, so that either one catches a slip.
const forbid = (files, patterns) => ({
  files,
  rules: { 'no-restricted-imports': ['error', { patterns }] },
});

export default tseslint.config(
  { ignores: ['node_modules/**', '.angular/**'] },
  ...tseslint.configs.recommended,
  forbid(['src/replay/**/*.ts'], ['@babylonjs/*', '@angular/*', '**/scene/*', '**/ui/*']),
  forbid(['src/scene/**/*.ts'], ['@angular/*', '**/ui/*']),
);
