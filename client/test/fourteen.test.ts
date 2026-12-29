import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import type { Draw } from '../src/replay/kit/draw';
import { buildPlan, type Plan } from '../src/replay/kit/plan';
import { render } from '../src/replay/kit/render';
import type { Scripts } from '../src/replay/kit/script';
import type { Fight, FightEvent, SourceLook } from '../src/replay/types';

// The skills that items send out, each with a picture of its own (task 39).

const read = (path: string) => JSON.parse(readFileSync(new URL(`../${path}`, import.meta.url), 'utf8'));
const scripts: Scripts = read('public/skill-scripts.json');
const colors = read('public/effects.json');
const skills = [
  'cleave', 'power-strike', 'shield-bash', 'throwing-knives', 'cut-throat', 'quick-shot', 'burning-hands',
  'magic-missile', 'guiding-bolt', 'inflict-wounds', 'bless', 'blade-flourish', 'thunderwave', 'faerie-fire',
];
const byWeapon = ['cleave', 'power-strike', 'shield-bash', 'cut-throat', 'quick-shot', 'blade-flourish'];

const spawn = (unitId: number, col: number, row: number, side: 'player' | 'enemy' = 'enemy'): FightEvent =>
  ({ t: 0, type: 'spawn', unitId, side, name: `u${unitId}`, cell: { col, row }, facing: 1, hp: 90, maxHp: 90 });
const four = [spawn(1, 3, 3, 'player'), spawn(2, 3, 4), spawn(3, 5, 5), spawn(4, 1, 5)];
const look: SourceLook = {
  kind: ['physical'], element: [], spread: [], reach: ['melee'], classes: [], shape: 'single',
  targets: 'enemies', effects: ['damage'], poses: { 1: 'melee' },
};
const planOf = (events: FightEvent[]): Plan => buildPlan({
  board: { cols: 7, rows: 8, playerRows: 4 }, events, units: {}, looks: Object.fromEntries(skills.map((s) => [s, look])), gear: {},
} as unknown as Fight, scripts, colors);
const hit = (source: string, targetId: number, t = 2000): FightEvent =>
  ({ t, type: 'damage', unitId: 1, targetId, sourceId: source, amount: 3, hpLeft: 80 });
const cast = (skillId: string): FightEvent =>
  ({ t: 2000, type: 'cast', unitId: 1, skillId, targetId: 2, facing: 1, cells: [{ col: 3, row: 4 }] });
const auto = (skillId: string): FightEvent => ({ ...cast(skillId), type: 'autoCast', reason: 'item' });

type Call = { name: string; args: unknown[] };
function drawn(plan: Plan, t: number): Call[] {
  const calls: Call[] = [];
  render(plan, t, new Proxy({}, { get: (_, name) => (...args: unknown[]) => calls.push({ name: String(name), args }) }) as Draw);
  return calls;
}
const pieces = (skill: string) => {
  const script = scripts.skills[skill] as unknown as Record<string, { p: string }[]>;
  return (script['any'] ?? script['melee']).map((s) => s.p).sort().join(' ');
};

describe('the fourteen that items send out', () => {
  it('have a script each, for either weapon where the weapon makes the act', () => {
    for (const skill of skills) expect(scripts.skills[skill], skill).toBeDefined();
    for (const skill of byWeapon) {
      const script = scripts.skills[skill];
      expect(script.melee?.length && script.ranged?.length, skill).toBeTruthy();
    }
  });

  it('are all that any item sends out, but for those with a picture from before', () => {
    const items: { rows: { effect: unknown }[] }[] = JSON.parse(readFileSync(new URL('../../data/definitions/items/items.json', import.meta.url), 'utf8'));
    const sent = new Set<string>();
    const look = (at: unknown): void => {
      if (!at || typeof at !== 'object') return;
      const { type, skill } = at as { type?: string; skill?: unknown };
      if (type === 'castSkill' && typeof skill === 'string') sent.add(skill);
      Object.values(at).forEach(look);
    };
    look(items);
    expect(sent.size).toBeGreaterThan(10);
    for (const skill of sent) expect(scripts.skills[skill], skill).toBeDefined();
  });

  it('are none of them another one over again', () => {
    expect(new Set(skills.map(pieces)).size).toBe(skills.length);
  });

  it('show the same skill whether used or sent out by an item', () => {
    for (const skill of skills) {
      const strange = (event: FightEvent) => {
        const scene = planOf([...four, event, hit(skill, 2), { t: 9000, type: 'end' }]).scenes.find((s) => s.source === skill)!;
        return scene.steps.map((s) => s.p);
      };
      const own = strange(cast(skill));
      const sent = strange(auto(skill));
      expect(sent.length, skill).toBeGreaterThan(0);
      // Only the moves of whoever acts are left out: they go on with what they were doing.
      const moves = ['crouch', 'raise', 'lunge', 'sidle', 'vanish', 'arrive'];
      expect(sent.filter((p) => !own.includes(p)), skill).toEqual([]);
      expect(sent.some((p) => moves.includes(p)), skill).toBe(false);
    }
  });
});

describe('knives that go where chance sends them', () => {
  it('fly one for each blow, to whoever it struck', () => {
    const plan = planOf([...four, cast('throwing-knives'), hit('throwing-knives', 2), hit('throwing-knives', 4), hit('throwing-knives', 2), { t: 9000, type: 'end' }]);
    const stuck = new Set(drawn(plan, 2450).filter((c) => c.name === 'sprite' && c.args[0] === 'knife').map((c) => Math.round(c.args[1] as number)));
    const [near, far] = [plan.whereIs(2, 2450).x, plan.whereIs(4, 2450).x].map(Math.round);
    expect(stuck).toContain(near);
    expect(stuck).toContain(far);
  });
});

describe('what a skill leaves on someone', () => {
  const lasting = (events: FightEvent[]) => planOf([...four, ...events, { t: 9000, type: 'end' }]).scenes.filter((s) => s.source.includes(' of '));

  it('has stars only when the blow stuns, and for as long as that', () => {
    expect(lasting([cast('shield-bash'), hit('shield-bash', 2)])).toEqual([]);
    const [stars] = lasting([
      cast('shield-bash'), hit('shield-bash', 2),
      { t: 2000, type: 'statusApply', unitId: 1, targetId: 2, sourceId: 'shield-bash', status: 'stun', durationMs: 1200, stacks: 1 } as FightEvent,
      { t: 3200, type: 'statusExpire', unitId: 2, status: 'stun', stacks: 0 } as FightEvent,
    ]);
    expect(stars.steps.some((s) => s.p === 'dizzy')).toBe(true);
  });
});
