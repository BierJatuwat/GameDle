import { readdirSync, readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { blend } from '../src/replay/kit/math';

const PAGES = new URL('../../src/IdleRpg.Web/wwwroot/', import.meta.url);
const COLOUR = /#[0-9a-f]{3,8}\b(?=['"; )])|\brgba?\(\s*\d/gi;

describe('the colours of the pages', () => {
  it('are written in style.css alone, and those of the enemies in enemies.js', () => {
    const files = readdirSync(PAGES).filter((name) => /\.(css|js|html)$/.test(name) && !['style.css', 'enemies.js'].includes(name));
    expect(files.length).toBeGreaterThan(8);
    for (const name of files) expect([name, readFileSync(new URL(name, PAGES), 'utf8').match(COLOUR)]).toEqual([name, null]);
    const [head, rest] = readFileSync(new URL('style.css', PAGES), 'utf8').split(/\n\}\r?\n/, 2);
    expect(head).toContain('--ink:');
    expect(rest.match(COLOUR)).toBeNull();
  });

  it('are all there: no page asks for one that is not', () => {
    const all = readdirSync(PAGES).filter((name) => /\.(css|js|html)$/.test(name))
      .map((name) => readFileSync(new URL(name, PAGES), 'utf8')).join('\n');
    const had = new Set([...all.matchAll(/(--[\w-]+)\s*:/g), ...all.matchAll(/setProperty\('(--[\w-]+)'/g)].map((m) => m[1]));
    const asked = new Set([...[...all.matchAll(/var\((--[\w-]+)\)/g)].map((m) => m[1]), ...[...all.matchAll(/\bpaint\('([\w-]+)'\)/g)].map((m) => `--${m[1]}`)]);
    expect([...asked].filter((name) => !had.has(name))).toEqual([]);
  });
});

describe('mixing two colours', () => {
  it('goes from one to the other', () => {
    expect(blend('#000000', '#ff8040', 0)).toBe('#000000');
    expect(blend('#000000', '#ff8040', 1)).toBe('#ff8040');
    expect(blend('#000000', '#ff8040', 0.5)).toBe('#804020');
  });
});
