import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import type { Draw } from '../src/replay/kit/draw';
import { buildPlan, type Plan } from '../src/replay/kit/plan';
import { render } from '../src/replay/kit/render';
import { problems, type Scripts } from '../src/replay/kit/script';
import type { Fight, FightEvent, SourceLook } from '../src/replay/types';

// The pictures made for one item or one set (task 39): the birds, the shots that part, and the fire that stacks.

const read = (path: string) => JSON.parse(readFileSync(new URL(`../${path}`, import.meta.url), 'utf8'));
const scripts: Scripts = read('public/skill-scripts.json');
const colors = read('public/effects.json');
const board = { cols: 7, rows: 8, playerRows: 4 };

const spawn = (unitId: number, col: number, row: number, side: 'player' | 'enemy' = 'enemy'): FightEvent =>
  ({ t: 0, type: 'spawn', unitId, side, name: `u${unitId}`, cell: { col, row }, facing: 1, hp: 10, maxHp: 10 });
const three = [spawn(1, 3, 3, 'player'), spawn(2, 3, 4), spawn(3, 5, 5)];
const spell: SourceLook = {
  kind: ['spell'], element: ['fire'], spread: [], reach: ['ranged'], classes: [], shape: 'single',
  targets: 'enemies', effects: ['damage'], poses: { 1: 'ranged' },
};
const planOf = (events: FightEvent[]): Plan => buildPlan({
  board, events, units: {}, looks: { 'crow-swarm': { ...spell, element: [] }, fireball: spell, 'set:ash': spell },
  gear: { 1: { worn: { 'item:odd-staff': 'weapon' }, copies: { fireball: 'item:odd-staff' } } },
} as unknown as Fight, scripts, colors);

type Call = { name: string; args: unknown[] };
function drawn(plan: Plan, t: number): Call[] {
  const calls: Call[] = [];
  render(plan, t, new Proxy({}, { get: (_, name) => (...args: unknown[]) => calls.push({ name: String(name), args }) }) as Draw);
  return calls;
}
const crows = (plan: Plan, t: number) => drawn(plan, t)
  .filter((c) => c.name === 'sprite' && String(c.args[0]).startsWith('crow'))
  .map((c) => ({ x: c.args[1] as number, y: c.args[2] as number, z: c.args[3] as number }));
const middle = (all: { x: number; z: number }[]) =>
  ({ x: all.reduce((n, p) => n + p.x, 0) / all.length, z: all.reduce((n, p) => n + p.z, 0) / all.length });

describe('the birds round the one who called them', () => {
  const area = (t: number, col: number, row: number): FightEvent =>
    ({ t, type: 'areaCreate', unitId: 1, areaId: 7, sourceId: 'crow-swarm', cells: [{ col, row }], durationMs: 8000 - t });
  const bite: FightEvent = { t: 4000, type: 'damage', unitId: 1, targetId: 2, sourceId: 'crow-swarm', amount: 3, hpLeft: 7 };
  const plan = planOf([
    ...three, { t: 1000, type: 'cast', unitId: 1, skillId: 'crow-swarm', targetId: 0, facing: 1, cells: [{ col: 3, row: 3 }] }, area(1000, 3, 3),
    bite, { t: 5000, type: 'move', unitId: 1, from: { col: 3, row: 3 }, to: { col: 2, row: 3 }, durationMs: 600 }, area(5600, 2, 3),
    { t: 8000, type: 'areaExpire', areaId: 7 }, { t: 12000, type: 'end' },
  ]);

  it('are one flock however often the log tells of the area', () => {
    expect(plan.scenes.filter((s) => s.steps.some((step) => step.p === 'flock'))).toHaveLength(1);
  });

  it('go along with whoever walks', () => {
    for (const t of [3000, 5300, 7000]) {
      const [birds, holder] = [middle(crows(plan, t)), plan.whereIs(1, t)];
      expect(Math.hypot(birds.x - holder.x, birds.z - holder.z)).toBeLessThan(0.7);
    }
    expect(plan.whereIs(1, 7000).x).not.toBeCloseTo(plan.whereIs(1, 3000).x);
  });

  it('strike at the moment of the damage, and only then', () => {
    const prey = plan.whereIs(2, 4000);
    const nearest = (t: number) => Math.min(...crows(plan, t).map((p) => Math.hypot(p.x - prey.x, p.z - prey.z)));
    expect(nearest(4000)).toBeLessThan(0.25);
    const strike = (t: number) => drawn(plan, t).filter((c) => c.name === 'beam').length;
    expect([strike(3950), strike(4050), strike(4400)]).toEqual([0, 1, 0]);
  });

  it('climb away when it is over, and are gone', () => {
    const high = (t: number) => Math.max(...crows(plan, t).map((p) => p.y));
    expect(high(8500)).toBeGreaterThan(high(7900));
    expect(crows(plan, 9000)).toEqual([]);
  });

  it('are where they are at a moment however it is come to', () => {
    const at = drawn(plan, 5320);
    drawn(plan, 8200);
    drawn(plan, 1200);
    expect(drawn(plan, 5320)).toEqual(at);
  });
});

describe('several shots of one use', () => {
  const copy = (targetId: number, cell: { col: number; row: number }): FightEvent =>
    ({ t: 2000, type: 'autoCast', unitId: 1, skillId: 'fireball', targetId, facing: 1, cells: [cell], reason: 'copy' });
  const cast: FightEvent = { t: 2000, type: 'cast', unitId: 1, skillId: 'fireball', targetId: 2, facing: 1, cells: [{ col: 3, row: 4 }] };
  const hit = (targetId: number): FightEvent => ({ t: 2000, type: 'damage', unitId: 1, targetId, sourceId: 'fireball', amount: 1, hpLeft: 9 });
  const bolts = (plan: Plan) => plan.scenes.flatMap((s) => s.steps.filter((step) => step.p === 'bolt'));

  it('part from the tip of the item, each on a way of its own', () => {
    const shots = bolts(planOf([...three, cast, hit(2), copy(3, { col: 5, row: 5 }), hit(3), copy(2, { col: 3, row: 4 }), hit(2)]));
    expect(shots).toHaveLength(3);
    expect(new Set(shots.map((step) => step['bend'])).size).toBe(3);
    const { y, tip } = scripts.slots['weapon'];
    expect(shots.every((step) => step['sy'] === y + tip!)).toBe(true);
  });

  it('is straight as ever when there is one', () => {
    expect(bolts(planOf([...three, cast, hit(2)])).every((step) => step['bend'] === undefined)).toBe(true);
  });
});

describe('fire on someone', () => {
  const burn = (t: number, stacks: number): FightEvent =>
    ({ t, type: 'statusApply', unitId: 1, targetId: 2, status: 'burn', sourceId: 'fireball', durationMs: 6000, stacks });
  const out = (t: number, stacks: number): FightEvent => ({ t, type: 'statusExpire', unitId: 2, status: 'burn', stacks });
  const burning = (plan: Plan) => plan.scenes.filter((s) => s.steps.some((step) => step.p === 'alight'));
  const plan = planOf([...three, burn(1000, 1), burn(2000, 2), burn(3000, 3), out(7000, 2), out(9000, 0), { t: 12000, type: 'end' }]);

  it('is one picture from the first of it to the last', () => {
    expect(burning(plan).map((s) => [s.impact, s.end])).toEqual([[1000, 9000]]);
    expect(drawn(plan, 9100)).toEqual([]);
  });

  it('is more with every burn on them, and less as they go out', () => {
    const size = (t: number) => drawn(plan, t).filter((c) => c.name === 'sprite').length;
    expect(size(2500)).toBeGreaterThan(size(1500));
    expect(size(3500)).toBeGreaterThan(size(2500));
    expect(size(7500)).toBeLessThan(size(6500));
  });

  it('goes out with whoever falls', () => {
    const fallen = planOf([...three, burn(1000, 1), { t: 2000, type: 'death', unitId: 2 }, { t: 5000, type: 'end' }]);
    expect(burning(fallen)[0].end).toBe(2000);
  });

  it('that a set sets off is drawn in, then bursts, and sparks on the wearer once', () => {
    const blown = planOf([
      ...three, burn(1000, 1),
      { t: 3000, type: 'autoCast', unitId: 1, skillId: 'set:ash', targetId: 2, facing: 1, cells: [{ col: 3, row: 4 }], reason: 'item' },
      { t: 3000, type: 'damage', unitId: 1, targetId: 2, sourceId: 'set:ash', amount: 4, hpLeft: 2 }, out(3000, 0), { t: 9000, type: 'end' },
    ]);
    const scenes = blown.scenes.filter((s) => s.source === 'set:ash');
    expect(scenes).toHaveLength(1);
    const [scene] = scenes;
    const first = (p: string) => scene.steps.find((step) => step.p === p)!;
    expect(first('implode').at + first('implode').ms).toBeLessThanOrEqual(first('blast').at);
    expect(scene.steps.filter((step) => step.p === 'glint')).toHaveLength(1);
    expect(scene.spots.target[0].unitId).toBe(2);
  });
});

describe('the file of scripts', () => {
  it('is looked over in what stays and in what items do, too', () => {
    const bad = structuredClone(scripts);
    bad.statuses['burn'][0].p = 'no-such-piece';
    bad.items['set:ash'].any![0].ms = 0;
    bad.skills['crow-swarm'].lasting = [{ p: 'alight', on: 'nowhere' as never, at: 0, ms: 10 }];
    expect(problems(bad)).toHaveLength(3);
  });
});
