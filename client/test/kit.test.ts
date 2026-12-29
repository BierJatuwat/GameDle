import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import type { Draw } from '../src/replay/kit/draw';
import { BLADES } from '../src/replay/kit/pieces';
import { buildPlan, CELL_MS, FLASH_GAP_MS, type Plan } from '../src/replay/kit/plan';
import { render } from '../src/replay/kit/render';
import { GENERIC_KINDS, HELPING, problems, stepsFor, type Scripts } from '../src/replay/kit/script';
import type { Cell, Fight, FightEvent, SourceLook } from '../src/replay/types';

const read = (path: string) => JSON.parse(readFileSync(new URL(`../${path}`, import.meta.url), 'utf8'));
const scripts: Scripts = read('public/skill-scripts.json');
const colors = read('public/effects.json');
const board = { cols: 7, rows: 8, playerRows: 4 };

const spawn = (unitId: number, col: number, row: number, side: 'player' | 'enemy' = 'player'): FightEvent =>
  ({ t: 0, type: 'spawn', unitId, side, name: `u${unitId}`, cell: { col, row }, facing: 1, hp: 10, maxHp: 10 });
const look = (more: Partial<SourceLook> = {}): SourceLook => ({
  kind: ['weapon'], element: [], spread: [], reach: ['melee'], classes: ['Fighter'], shape: 'single',
  targets: 'enemies', effects: ['damage'], poses: { 1: 'melee' }, ...more,
});
const fight = (events: FightEvent[], looks: Record<string, SourceLook> = {}): Fight =>
  ({ board, events, units: {}, looks }) as unknown as Fight;
const cast = (t: number, skillId: string, cells: Cell[] = [], unitId = 1, targetId = 2): FightEvent =>
  ({ t, type: 'cast', unitId, skillId, targetId, facing: 1, cells });
const damage = (t: number, targetId: number, sourceId: string, unitId = 1): FightEvent =>
  ({ t, type: 'damage', unitId, targetId, sourceId, amount: 5, hpLeft: 5 });
const two = [spawn(1, 3, 3), spawn(2, 3, 4, 'enemy'), spawn(3, 4, 4, 'enemy')];
const planOf = (events: FightEvent[], looks?: Record<string, SourceLook>): Plan =>
  buildPlan(fight(events, looks), scripts, colors);

/** Everything asked to be drawn at a moment, written down. */
function drawn(plan: Plan, t: number, options = {}): string[] {
  const calls: string[] = [];
  const draw = new Proxy({}, {
    get: (_, name) => (...args: unknown[]) => calls.push(`${String(name)} ${JSON.stringify(args)}`),
  }) as Draw;
  render(plan, t, draw, options);
  return calls;
}
const tiles = (calls: string[]): string[] => calls.filter((c) => c.startsWith('tile '))
  .map((c) => JSON.stringify(JSON.parse(c.slice(5))[0])).sort();

describe('the file of scripts', () => {
  it('is well formed', () => {
    expect(problems(scripts)).toEqual([]);
  });

  it('says what is wrong with a bad one', () => {
    const bad: Scripts = structuredClone(scripts);
    bad.skills['x'] = { melee: [{ p: 'nothing', on: 'nowhere' as never, at: 0.5, ms: 0 }] };
    expect(problems(bad)).toHaveLength(5);
  });

  it('draws nothing that helps as a blow', () => {
    for (const kind of HELPING) {
      const pieces = scripts.generic[kind].any!.map((step) => step.p);
      expect(pieces.filter((p) => BLADES.includes(p)), kind).toEqual([]);
    }
  });

  it('has a plain script for every kind', () => {
    for (const kind of GENERIC_KINDS) expect(scripts.generic[kind].any!.length, kind).toBeGreaterThan(0);
  });
});

describe('the first twelve', () => {
  const twelve = [
    'earthshaker', 'battle-cry', 'shadow-step', 'toxic-cloud', 'arrow-rain', 'piercing-shot', 'flame-strike',
    'mass-cure-wounds', 'shatter', 'heroism', 'fireball', 'chain-lightning',
  ];

  it('each have a script for either weapon', () => {
    for (const id of twelve) {
      for (const pose of ['melee', 'ranged'] as const) expect(stepsFor(scripts.skills[id], pose), id).not.toBeNull();
    }
  });

  it('are drawn differently with a bow where the act is different', () => {
    for (const id of ['earthshaker', 'arrow-rain', 'piercing-shot', 'shadow-step']) {
      expect(scripts.skills[id].ranged, id).not.toEqual(scripts.skills[id].melee);
    }
  });
});

describe('which script a skill gets', () => {
  const kindOf = (more: Partial<SourceLook>) =>
    planOf([...two, cast(2000, 'x', [{ col: 3, row: 4 }]), damage(2000, 2, 'x')], { x: look(more) }).scenes[0].generic;

  it('goes by what it aims at and does', () => {
    expect(kindOf({})).toBe('strike');
    expect(kindOf({ poses: { 1: 'ranged' } })).toBe('shot');
    expect(kindOf({ shape: 'line' })).toBe('line');
    expect(kindOf({ shape: 'chain' })).toBe('chain');
    expect(kindOf({ shape: 'cone' })).toBe('sweep');
    expect(kindOf({ shape: 'cone', kind: ['spell'], reach: ['ranged'] })).toBe('cone');
    expect(kindOf({ targets: 'allies', effects: ['heal'] })).toBe('heal');
    expect(kindOf({ targets: 'self', effects: ['buff'] })).toBe('buff');
    expect(kindOf({ targets: 'allies', effects: ['shield'] })).toBe('shield');
  });
});

describe('when it is drawn', () => {
  const at = (events: FightEvent[]) => planOf(events, { x: look() }).scenes.find((s) => s.source === 'x')!;

  it('keeps the moment of the event as the moment of the blow', () => {
    for (const t of [0, 120, 5000]) expect(at([...two, cast(t, 'x'), damage(t, 2, 'x')]).impact).toBe(t);
  });

  it('shortens the wind-up to the room there is, and not what follows', () => {
    const basic: FightEvent = { t: 1900, type: 'basicAttack', unitId: 1, targetId: 2, facing: 1 };
    const roomy = at([...two, cast(3000, 'x'), damage(3000, 2, 'x')]);
    const tight = at([...two, basic, cast(2000, 'x'), damage(2000, 2, 'x')]);
    expect(roomy.windup).toBe(1);
    expect(tight.impact - tight.start).toBe(100);
    expect(tight.end - tight.impact).toBe(roomy.end - roomy.impact);
  });

  it('stops a wind-up where the caster is stopped, and draws no blow', () => {
    const events: FightEvent[] = [
      ...two,
      { t: 1000, type: 'castStart', unitId: 1, skillId: 'x', castMs: 1000, targetId: 2, facing: 1, cells: [{ col: 3, row: 4 }] },
      { t: 1700, type: 'castInterrupted', unitId: 1, skillId: 'x' },
    ];
    const plan = planOf(events, { x: look() });
    expect(drawn(plan, 1680).length).toBeGreaterThan(0);
    expect(drawn(plan, 1700)).toEqual([]);
    expect(drawn(plan, 2000)).toEqual([]);
  });

  it('asks for the same at a moment however that moment is reached', () => {
    const plan = planOf([...two, cast(2000, 'x', [{ col: 3, row: 4 }]), damage(2000, 2, 'x')], { x: look() });
    const forward: string[][] = [];
    for (let t = 1700; t < 2600; t += 50) forward.push(drawn(plan, t));
    for (let t = 2550, i = forward.length - 1; t >= 1700; t -= 50, i--) expect(drawn(plan, t)).toEqual(forward[i]);
    expect(forward.flat().length).toBeGreaterThan(0);
  });

  it('lets no more than three flashes come in a second', () => {
    const events = [...two];
    for (let t = 2000; t < 3000; t += 100) events.push(cast(t, 'x'), damage(t, 2, 'x'));
    const lit = planOf(events, { x: look() }).scenes.filter((s) => s.flash).map((s) => s.impact);
    expect(lit.length).toBeGreaterThan(1);
    lit.slice(1).forEach((t, i) => expect(t - lit[i]).toBeGreaterThanOrEqual(FLASH_GAP_MS));
    expect(FLASH_GAP_MS * 3).toBeGreaterThan(1000);
  });

  it('keeps calm and keeps still when asked', () => {
    const plan = planOf([...two, cast(2000, 'x'), damage(2000, 2, 'x')], { x: look() });
    expect(drawn(plan, 2000).some((c) => c.startsWith('light '))).toBe(true);
    expect(drawn(plan, 2000, { calm: true }).some((c) => c.startsWith('light '))).toBe(false);
    expect(drawn(plan, 2000, { still: true }).some((c) => c.startsWith('shake '))).toBe(false);
  });
});

describe('the cells that light up', () => {
  const cells: Cell[] = [{ col: 3, row: 4 }, { col: 4, row: 4 }, { col: 3, row: 5 }];

  it('are those of the event and no others', () => {
    const plan = planOf([...two, cast(2000, 'x', cells), damage(2000, 2, 'x')], { x: look({ shape: 'cone' }) });
    const seen = new Set<string>();
    for (let t = 1500; t < 3500; t += 20) for (const cell of tiles(drawn(plan, t))) seen.add(cell);
    expect([...seen].sort()).toEqual(cells.map((c) => JSON.stringify(c)).sort());
  });

  it('are those of the event in the recorded fights', () => {
    for (const name of [1, 2, 3]) {
      const recorded = read(`test/fixtures/fight-${name}.json`);
      const plan = buildPlan(fight(recorded.events), scripts, colors);
      for (const scene of plan.scenes) {
        const events = (recorded.events as FightEvent[]).filter((e) => e.t === scene.impact &&
          e.unitId === scene.unitId && e.cells && (e.skillId ?? e.sourceId) === scene.source);
        expect(scene.cells.map((s) => s.cell)).toEqual(events[0]?.cells ?? []);
        if (scene.cells.length > 0) {
          expect(scene.end).toBeGreaterThanOrEqual(scene.impact + CELL_MS);
        }
      }
    }
  });
});

describe('strengthening and weakening', () => {
  const change = (t: number, targetId: number): FightEvent =>
    ({ t, type: 'modifierApply', unitId: 1, targetId, sourceId: 'x' });

  it('shows one arrow for each one reached, and none for what is there from the start', () => {
    const plan = planOf([...two, change(0, 1), change(2000, 1), change(2000, 1),
      change(2000, 2)]);
    expect(plan.scenes.map((s) => s.steps[0].p)).toEqual(['up', 'down']);
  });
});
