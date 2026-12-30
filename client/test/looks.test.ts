import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { enemyLook, goneFrom, groupHint, NO_LOOKS } from '../../src/IdleRpg.Web/wwwroot/looks.js';
import { compose, outfit, type ModelLooks, type OwnModels } from '../src/scene/models';

const read = (path: string) => JSON.parse(readFileSync(new URL(path, import.meta.url), 'utf8'));
const shipped = read('../../src/IdleRpg.Web/wwwroot/showcase.json').fights;
const look = { class: null, ref: null, weapon: null, offHand: null };

const known = {
  enemies: ['slime'], groups: ['nest'], companions: ['golem'], weapons: ['glaive'], items: ['orb'], skills: ['zap'],
};

describe('a sample fight', () => {
  it('that asks for something the game no longer has says what', () => {
    expect(goneFrom({ preset: 'nest', custom: { skills: [{ skill: 'zap' }], weapon: 'glaive' } }, known)).toEqual([]);
    expect(goneFrom({
      preset: 'warren',
      custom: { weapon: 'banjo', companion: { type: 'wolf' }, equipment: { ring: { item: 'band' } }, skills: [{ skill: 'hum' }] },
    }, known)).toEqual(['กลุ่มศัตรู warren', 'อาวุธ banjo', 'คู่หู wolf', 'ไอเทม band', 'สกิล hum']);
    expect(goneFrom({
      play: {
        party: [{ custom: { equipment: { ring: { item: 'band' } } } }],
        draft: { encounters: [{ waves: [{ enemies: [{ enemy: 'slime' }, { enemy: 'ogre' }] }] }] },
      },
    }, known)).toEqual(['ไอเทม band', 'ศัตรู ogre']);
  });

  it('is left as it is when the page could not ask what there is', () => {
    expect(shipped.length).toBeGreaterThan(5);
    expect(shipped.flatMap((fight: object) => goneFrom(fight, null))).toEqual([]);
  });
});

describe('looks on the pages', () => {
  const told = { ...NO_LOOKS, enemies: { slime: { label: 'Slime', fill: '#000' } }, unknownEnemy: { fill: '#111' }, groups: { nest: { hint: 'รัง' } } };

  it('are what the server said, and a plain one for what it does not know', () => {
    expect(enemyLook('slime', told)).toEqual({ label: 'Slime', fill: '#000' });
    expect(enemyLook('ogre', told)).toEqual({ fill: '#111', label: 'ogre', about: '', boss: false });
    expect(enemyLook('constructor', told).label).toBe('constructor');
    expect([groupHint('nest', told), groupHint('warren', told)]).toEqual(['รัง', '']);
  });

  it('give the 3D board its models, and a pawn to what has none', () => {
    const models = compose(read('../public/models.json') as OwnModels, {
      enemies: { slime: { model: { model: 'skeletons/Skeleton_Minion' } }, wisp: {} },
      companions: { golem: {} },
      weapons: { glaive: { model: 'adventurers/sword_1handed', attack: 'slice' }, odd: {} },
    } as ModelLooks);
    expect(outfit(models, { ...look, kind: 'enemy', ref: 'slime' }).unit).not.toBeNull();
    expect(outfit(models, { ...look, kind: 'enemy', ref: 'wisp' }).unit).toBeNull();
    expect(outfit(models, { ...look, kind: 'companion', ref: 'golem', weapon: 'glaive' }).weapon?.attack).toBe('slice');
    expect(Object.keys(models.weapons)).toEqual(['glaive']);
  });
});
