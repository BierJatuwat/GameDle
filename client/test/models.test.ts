import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { compose, outfit, type ModelLooks, type OwnModels } from '../src/scene/models';

const file = (path: string) => new URL(path, import.meta.url);
const read = (path: string) => JSON.parse(readFileSync(file(path), 'utf8'));
// As the board puts it together: its own file, and what data/definitions/looks/ says.
const models = compose(read('../public/models.json') as OwnModels, read('../../data/definitions/looks/looks.json') as ModelLooks);
const locked = readFileSync(file('../../data/ids.lock'), 'utf8').split(/\r?\n/).map((line) => line.split(' '));
const ids = (kind: string) => locked.filter(([k]) => k === kind).map(([, id]) => id);
const classes = Object.keys(
  JSON.parse(readFileSync(file('../../data/definitions/character/class-base-stats.json'), 'utf8')).classes);
const look = { class: null, ref: null, weapon: null, offHand: null };

const stored = (name: string) => existsSync(file(`../public/models/${name}.glb`));

describe('models.json', () => {
  it('has a model for every class', () => {
    expect(classes.length).toBeGreaterThan(0);
    for (const id of classes) {
      expect(outfit(models, { ...look, kind: 'character', class: id }).unit, id).not.toBeNull();
    }
  });

  it('has a model for every enemy', () => {
    expect(ids('enemy').length).toBeGreaterThan(0);
    for (const id of ids('enemy')) {
      expect(outfit(models, { ...look, kind: 'enemy', ref: id }).unit, id).not.toBeNull();
    }
  });

  it('draws every weapon of the game', () => {
    expect(ids('weapon').length).toBeGreaterThan(0);
    for (const id of ids('weapon')) expect(models.weapons[id], id).toBeDefined();
  });

  it('draws what it does not know as a pawn rather than failing', () => {
    for (const unknown of [
      { ...look, kind: 'enemy' as const, ref: 'dragon' },
      { ...look, kind: 'companion' as const, ref: 'wolf' },
      { ...look, kind: 'character' as const, class: 'constructor' },
      { ...look, kind: 'enemy' as const, ref: 'toString', weapon: 'banjo' },
    ]) {
      expect(outfit(models, unknown)).toEqual({ unit: null, weapon: null, offHand: null });
    }
    expect(outfit(models, undefined).unit).toBeNull();
  });

  it('names only files, weapons and animations that are there', () => {
    const units = [models.character, models.enemy, models.companion].flatMap((table) => Object.values(table));
    for (const unit of units) {
      expect(stored(unit.model), unit.model).toBe(true);
      if (unit.shield) expect(stored(unit.shield), unit.shield).toBe(true);
      for (const weapon of [unit.holds, unit.offHand]) {
        if (weapon) expect(models.weapons[weapon], weapon).toBeDefined();
      }
    }
    for (const [id, weapon] of Object.entries(models.weapons)) {
      expect(!!weapon.model !== !!weapon.shape, id).toBe(true);
      if (weapon.model) expect(stored(weapon.model), id).toBe(true);
      expect(models.clips[weapon.attack], id).toBeDefined();
      if (weapon.idle) expect(models.clips[weapon.idle], id).toBeDefined();
    }
  });

  it('every character file has every animation the page plays', () => {
    const units = [models.character, models.enemy, models.companion].flatMap((table) => Object.values(table));
    for (const name of new Set(units.map((unit) => unit.model))) {
      const bytes = readFileSync(file(`../public/models/${name}.glb`));
      const json = JSON.parse(bytes.subarray(20, 20 + bytes.readUInt32LE(12)).toString('utf8'));
      const has = new Set(json.animations.map((a: { name: string }) => a.name));
      for (const clip of Object.values(models.clips)) expect(has, `${name}: ${clip.animation}`).toContain(clip.animation);
      expect(bytes.length, `${name} is over 1 MB`).toBeLessThanOrEqual(1024 * 1024);
    }
  });

  it('keeps the licence of each pack beside its files', () => {
    for (const pack of readdirSync(file('../public/models/'))) {
      expect(stored(pack) || existsSync(file(`../public/models/${pack}/LICENSE.txt`)), pack).toBe(true);
    }
  });
});
