import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';

const source = fileURLToPath(new URL('../src', import.meta.url));

const files = (folder: string): string[] =>
  readdirSync(folder).flatMap((name) => {
    const path = join(folder, name);
    return statSync(path).isDirectory() ? files(path) : path.endsWith('.ts') ? [path] : [];
  });

/** Where each import of a file leads: a package name, or a folder under src/. */
const imports = (file: string): string[] =>
  [...readFileSync(file, 'utf8').matchAll(/(?:from\s+|import\s*\(\s*|^import\s+)['"]([^'"]+)['"]/gm)].map(([, to]) =>
    to.startsWith('.') ? relative(source, resolve(file, '..', to)).split(/[\\/]/)[0] : to);

const layers: [string, RegExp][] = [
  ['replay', /^(@babylonjs|@angular|scene$|ui$|app$)/],
  ['scene', /^(@angular|ui$|app$)/],
];

describe('layers', () => {
  it.each(layers)('%s/ leans only the right way', (layer, forbidden) => {
    for (const file of files(join(source, layer))) {
      expect(imports(file).filter((to) => forbidden.test(to)), relative(source, file)).toEqual([]);
    }
  });
});
