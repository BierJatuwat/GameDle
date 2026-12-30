import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';

const css = readFileSync(new URL('../../src/IdleRpg.Web/wwwroot/style.css', import.meta.url), 'utf8');
const colours = new Map([...css.split(/\n\}\r?\n/, 1)[0].matchAll(/--([\w-]+):\s*(#[0-9a-f]{6})\b/gi)].map((m) => [m[1], m[2]]));

const light = (name: string) => {
  const hex = colours.get(name);
  expect(hex, `--${name}`).toBeDefined();
  const [r, g, b] = [1, 3, 5].map((i) => {
    const v = parseInt(hex!.slice(i, i + 2), 16) / 255;
    return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
};
const ratio = (a: string, b: string) => {
  const [high, low] = [light(a), light(b)].sort((x, y) => y - x);
  return (high + 0.05) / (low + 0.05);
};

const GROUNDS = ['lowest', 'surface', 'low', 'container', 'high'];

describe('the colours of the pages are told apart', () => {
  it('words against every ground, at least 4.5 to 1', () => {
    for (const ink of ['ink', 'ink-soft', 'heading', 'accent', 'success', 'warning', 'error']) {
      for (const ground of GROUNDS) expect(ratio(ink, ground), `${ink} on ${ground}`).toBeGreaterThanOrEqual(4.5);
    }
  });

  it('words on what is filled, at least 4.5 to 1', () => {
    for (const [ink, ground] of [['on-primary', 'primary'], ['on-primary', 'primary-high'], ['accent', 'highest'], ['ink', 'highest'],
      ['error-ink', 'error-bg'], ['success-ink', 'success-bg'], ['on-error', 'error'], ['on-success', 'success'], ['ink', 'pick']]) {
      expect(ratio(ink, ground), `${ink} on ${ground}`).toBeGreaterThanOrEqual(4.5);
    }
  });

  it('the edges of fields and the ring of focus, at least 3 to 1', () => {
    for (const edge of ['outline', 'accent']) {
      for (const ground of GROUNDS) expect(ratio(edge, ground), `${edge} on ${ground}`).toBeGreaterThanOrEqual(3);
    }
  });
});
