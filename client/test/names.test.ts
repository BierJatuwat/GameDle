import { describe, expect, it } from 'vitest';
import { readFileSync } from 'node:fs';
import { SHAPES } from '../../src/IdleRpg.Web/wwwroot/enemies.js';
import { namer } from '../../src/IdleRpg.Web/wwwroot/names.js';

const names = { rain: 'Arrow Rain', bolt: 'Bolt', 'item:orb': 'Orb' };
const looks = { rain: { poses: { 1: 'ranged', 2: 'melee' } }, bolt: { poses: { 1: 'ranged' } } };

describe('what a skill is called', () => {
  // One with a bow, one with a sword: only the second's goes by another name.
  const name = namer({ looks, formNames: { rain: 'Blade Flurry' }, formNamesByUnit: { 1: {}, 2: { rain: 'Blade Flurry' } } }, names);

  it('goes by the weapon of the one who uses it', () => {
    expect(name('rain', 1)).toBe('Arrow Rain');
    expect(name('rain', 2)).toBe('Blade Flurry');
  });

  it('is every name it went by where the party is taken together', () => {
    expect(name('rain')).toBe('Arrow Rain / Blade Flurry');
    expect(name('bolt')).toBe('Bolt');
  });

  it('names an item and the skill it casts, a plain attack, and leaves the unknown as it is', () => {
    expect(name('item:orb/bolt', 1)).toBe('Orb → Bolt');
    expect(name('basic', 1)).toBe('โจมตีปกติ');
    expect(name('?', 7)).toBe('?');
  });

  it('still names the skills of a fight kept from before names went by unit', () => {
    const old = namer({ formNames: { rain: 'Blade Flurry' } }, names);
    expect([old('rain', 1), old('rain'), old('bolt', 1)]).toEqual(['Blade Flurry', 'Blade Flurry', 'Bolt']);
    expect(namer(null, names)('bolt')).toBe('Bolt');
  });
});

it('every kind of enemy has a shape that can be drawn', () => {
  const looks = JSON.parse(readFileSync(new URL('../../data/definitions/looks/looks.json', import.meta.url), 'utf8'));
  const drawn = [...Object.entries(looks.enemies), ...Object.entries(looks.spare.enemies)] as [string, { shape: string }][];
  expect(drawn.length).toBeGreaterThan(8);
  for (const [id, { shape }] of drawn) expect(Object.keys(SHAPES), id).toContain(shape);
});
