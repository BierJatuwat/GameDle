import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { themeId } from '../src/ui/theme';

const root = fileURLToPath(new URL('..', import.meta.url));
const read = (path: string) => JSON.parse(readFileSync(join(root, path), 'utf8'));
const themes = readdirSync(join(root, 'public/themes'));
const tavern = read('public/themes/tavern/theme.json');

// Every key path of a theme, so that a new theme cannot leave one out.
const shape = (value: unknown, at = ''): string[] =>
  value === null || typeof value !== 'object' || Array.isArray(value) ? [at]
    : Object.entries(value).flatMap(([key, inner]) => shape(inner, `${at}.${key}`));

// A theme may go without these altogether.
const optional = ['table', 'dust'];
const keys = (theme: unknown) =>
  shape(theme).filter((key) => !optional.some((name) => key === `.${name}` || key.startsWith(`.${name}.`))).sort();

describe('themes', () => {
  it('has the theme of the game and a second one that proves adding one is data only', () => {
    expect(themes).toEqual(expect.arrayContaining(['tavern', 'test-plain']));
  });

  it.each(themes)('%s has every field and every file it names', (id) => {
    const theme = read(`public/themes/${id}/theme.json`);
    expect(keys(theme)).toEqual(keys(tavern));
    for (const prop of theme.props) {
      if (prop.model) expect(existsSync(join(root, 'public/models', `${prop.model}.glb`)), prop.model).toBe(true);
    }
    if (theme.sound.ambient) expect(existsSync(join(root, 'public', theme.sound.ambient))).toBe(true);
  });

  it('asks for another theme only while developing', () => {
    expect(themeId('?theme=test-plain', true)).toBe('test-plain');
    expect(themeId('?theme=test-plain', false)).toBe('tavern');
    expect(themeId('?theme=../x', true)).toBe('tavern');
    expect(themeId('', true)).toBe('tavern');
  });

  it('leaves theme names and colours to the themes and their loader', () => {
    const files = (folder: string): string[] =>
      readdirSync(folder).flatMap((name) => {
        const path = join(folder, name);
        return statSync(path).isDirectory() ? files(path) : [path];
      });
    const models = themes.flatMap((id) => read(`public/themes/${id}/theme.json`).props)
      .flatMap((prop: { model?: string }) => (prop.model ? [prop.model.split('/')[1]] : []));
    const banned = new RegExp(
      `#[0-9a-fA-F]{3}(?:[0-9a-fA-F]{3}(?:[0-9a-fA-F]{2})?)?\\b|rgba?\\(|hsla?\\(|Color[34]\\(\\s*[0-9]|` +
      [...themes, ...models].join('|'));
    for (const file of files(join(root, 'src'))) {
      const name = relative(root, file).replace(/\\/g, '/');
      if (name === 'src/ui/theme.ts') continue;
      expect(readFileSync(file, 'utf8').match(banned)?.[0], name).toBeUndefined();
    }
  });
});
