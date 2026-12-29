import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import type { Draw } from '../src/replay/kit/draw';
import { ITEM_LAG_MS, ITEM_SCALE, SPARK_GAP_MS } from '../src/replay/kit/items';
import { buildPlan, CELL_MS, FLASH_GAP_MS, type Plan } from '../src/replay/kit/plan';
import { render } from '../src/replay/kit/render';
import type { Scripts } from '../src/replay/kit/script';
import { stateAt } from '../src/replay/state';
import { buildTimeline } from '../src/replay/timeline';
import type { Cell, Fight, FightEvent, SourceLook } from '../src/replay/types';
import { itemOf, itemsAtWork, MOST_NAMED } from '../../src/IdleRpg.Web/wwwroot/item-calls.js';

// What an item does in a fight (task 39). The items here are made up: nothing of theirs is written anywhere else.

const read = (path: string) => JSON.parse(readFileSync(new URL(`../${path}`, import.meta.url), 'utf8'));
const scripts: Scripts = read('public/skill-scripts.json');
const colors = read('public/effects.json');
const board = { cols: 7, rows: 8, playerRows: 4 };

const spawn = (unitId: number, col: number, row: number, side: 'player' | 'enemy' = 'player'): FightEvent =>
  ({ t: 0, type: 'spawn', unitId, side, name: `u${unitId}`, cell: { col, row }, facing: 1, hp: 10, maxHp: 10 });
const two = [spawn(1, 3, 3), spawn(2, 3, 4, 'enemy'), spawn(3, 4, 5, 'enemy')];
const attack: SourceLook = {
  kind: ['spell'], element: ['fire'], spread: [], reach: ['ranged'], classes: [], shape: 'cone',
  targets: 'enemies', effects: ['damage'], poses: { 1: 'ranged' },
};
const help: SourceLook = { ...attack, element: [], shape: 'self', targets: 'allies', effects: ['buff'] };
const swing = (t: number): FightEvent => ({ t, type: 'basicAttack', unitId: 1, targetId: 2, facing: 1 });
const sent = (t: number, skillId: string, cells: Cell[], more: Partial<FightEvent> = {}): FightEvent =>
  ({ t, type: 'autoCast', unitId: 1, skillId, targetId: 2, facing: 4, cells, reason: 'item', ...more });
const damage = (t: number, targetId: number, sourceId: string): FightEvent =>
  ({ t, type: 'damage', unitId: 1, targetId, sourceId, amount: 5, hpLeft: 5 });
const fight = (events: FightEvent[], looks: Record<string, SourceLook> = {}): Fight => ({
  board, events, looks, units: {},
  gear: { 1: { worn: { 'item:odd-ring': 'accessory', 'item:odd-boots': 'feet' }, copies: { bolt: 'item:odd-staff' } } },
}) as unknown as Fight;
const planOf = (events: FightEvent[], looks?: Record<string, SourceLook>): Plan => buildPlan(fight(events, looks), scripts, colors);

function drawn(plan: Plan, t: number): string[] {
  const calls: string[] = [];
  render(plan, t, new Proxy({}, {
    get: (_, name) => (...args: unknown[]) => calls.push(`${String(name)} ${JSON.stringify(args)}`),
  }) as Draw);
  return calls;
}
const lit = (plan: Plan, t: number) => drawn(plan, t).filter((c) => c.startsWith('tile '))
  .map((c) => JSON.stringify(JSON.parse(c.slice(5))[0])).sort();

const cells = [{ col: 3, row: 4 }, { col: 3, row: 5 }, { col: 4, row: 5 }];
const ring = 'item:odd-ring/fireball';
const looks = { [ring]: attack, 'item:odd-ring/bless': help, bolt: { ...attack, shape: 'single' }, fireball: attack };
const once = [...two, swing(2000), sent(2000, ring, cells), damage(2000, 2, ring), damage(2000, 3, ring)];

describe('a skill sent out by an item', () => {
  const plan = planOf(once, looks);
  const scene = plan.scenes.find((s) => s.source === ring)!;

  it('uses the script of the skill, smaller, with nothing written for the item', () => {
    const own = scripts.skills['fireball'].any!.find((step) => step.p === 'blast')!;
    const small = scene.steps.find((step) => step.p === 'blast')!;
    expect(small.size).toBeCloseTo((own.size ?? 1) * ITEM_SCALE);
    expect(small.ms).toBe(Math.round(own.ms * ITEM_SCALE));
    expect(scene.item).toBe('item:odd-ring');
  });

  it('lands just after the blow that set it off', () => {
    expect(scene.impact).toBe(2000 + ITEM_LAG_MS);
    expect(ITEM_LAG_MS).toBeLessThanOrEqual(150);
    expect(scene.start).toBeGreaterThanOrEqual(2000);
  });

  it('starts from the one it was set off against, and lights every cell of the event', () => {
    expect(scene.from).toEqual(scene.spots.target[0].place);
    const seen = new Set<string>();
    for (let t = 2000; t < 2000 + ITEM_LAG_MS + CELL_MS * 2; t += 20) for (const cell of lit(plan, t)) seen.add(cell);
    expect([...seen].sort()).toEqual(cells.map((c) => JSON.stringify(c)).sort());
  });

  it('sparks on the item, where it is worn', () => {
    const spark = scene.steps.find((step) => step.p === 'glint')!;
    expect(spark['y']).toBe(scripts.slots['accessory'].y);
    expect(scene.spots[spark.on][0].unitId).toBe(1);
  });

  it('starts help from the wearer', () => {
    const helped = planOf([...two, sent(2000, 'item:odd-ring/bless', [{ col: 3, row: 3 }], { targetId: 1 })], looks).scenes[0];
    expect(helped.from).toEqual(helped.land);
  });

  it('leaves the wearer at what it was doing', () => {
    const without = once.filter((e) => e.type !== 'autoCast');
    const a = stateAt(once, 2050);
    const b = stateAt(without, 2050);
    expect(a.units.get(1)).toEqual(b.units.get(1));
    const turns = (events: FightEvent[]) => buildTimeline(events, board, 5000).tracks.get(1)!.turns;
    expect(turns(once)).toEqual(turns(without));
    const body = drawn(plan, 2100).filter((c) => c.startsWith('body [1'));
    expect(body).toEqual([]);
  });

  it('is the same picture at a moment however it is come to', () => {
    const at = drawn(plan, 2210);
    drawn(plan, 5000);
    drawn(plan, 2050);
    expect(drawn(plan, 2210)).toEqual(at);
  });
});

describe('copies of a skill of its own', () => {
  const copy = { reason: 'copy' as const };
  const plan = planOf([
    ...two, { t: 2000, type: 'cast', unitId: 1, skillId: 'bolt', targetId: 2, facing: 1, cells: [cells[0]] }, damage(2000, 2, 'bolt'),
    sent(2000, 'bolt', [cells[0]], copy), damage(2000, 2, 'bolt'), sent(2000, 'bolt', [cells[2]], { ...copy, targetId: 3 }), damage(2000, 3, 'bolt'),
  ], looks);

  it('land one after another, each on its own', () => {
    const scenes = plan.scenes.filter((s) => s.source === 'bolt');
    expect(scenes).toHaveLength(3);
    expect(new Set(scenes.map((s) => s.impact)).size).toBe(3);
    expect(scenes.map((s) => s.cells.map((c) => c.cell))).toEqual([[cells[0]], [cells[0]], [cells[2]]]);
    expect(scenes.map((s) => s.item)).toEqual([null, 'item:odd-staff', 'item:odd-staff']);
  });
});

describe('what an item does by itself', () => {
  const heal = (t: number, sourceId: string): FightEvent =>
    ({ t, type: 'heal', unitId: 1, targetId: 1, sourceId, amount: 3, hp: 10 });

  it('sparks, but not again and again', () => {
    const plan = planOf([...two, heal(2000, 'item:odd-boots'), heal(2100, 'item:odd-boots'), heal(2000 + SPARK_GAP_MS, 'item:odd-boots')]);
    expect(plan.scenes.filter((s) => s.item).map((s) => s.impact)).toEqual([2000, 2000 + SPARK_GAP_MS]);
  });

  it('is no event when it is carried into the fight', () => {
    expect(itemOf({ ...heal(0, 'item:odd-boots'), type: 'modifierApply' }, fight([]))).toBeNull();
    expect(itemOf(heal(5, 'item:odd-boots'), fight([]))).toBe('item:odd-boots');
    expect(itemOf(heal(5, 'fireball'), fight([]))).toBeNull();
  });
});

describe('the names over the one who wears them', () => {
  it('tell each item once, the latest first, and only so many', () => {
    const many = [1, 2, 3, 4, 5].flatMap((n) => [sent(n * 10, `item:i${n}/x`, []), sent(n * 10, 'item:i1/x', [])]);
    const [{ unitId, items }] = itemsAtWork(many, fight([]));
    expect(unitId).toBe(1);
    expect(items).toHaveLength(MOST_NAMED);
    expect(items[0]).toEqual({ item: 'item:i1', t: 50 });
    expect(new Set(items.map((i: { item: string }) => i.item)).size).toBe(MOST_NAMED);
  });
});

describe('many items at once on a full board', () => {
  it('flash no more than three times a second', () => {
    const units = Array.from({ length: 20 }, (_, i) => spawn(i + 1, i % 7, Math.floor(i / 7) + (i < 7 ? 0 : 3), i < 7 ? 'player' : 'enemy'));
    const events = Array.from({ length: 40 }, (_, i) => sent(2000 + i * 60, ring, cells, { unitId: (i % 7) + 1 }));
    const flashes = planOf([...units, ...events], looks).scenes.filter((s) => s.flash && s.steps.some((step) => step.p === 'flash'))
      .map((s) => s.impact).sort((a, b) => a - b);
    for (let i = 1; i < flashes.length; i++) expect(flashes[i] - flashes[i - 1]).toBeGreaterThanOrEqual(FLASH_GAP_MS);
  });
});
