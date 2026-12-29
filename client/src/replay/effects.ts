// What is seen besides the units, laid out in time like them: swings, shots, blasts, sprays, the cells a
// skill covers and the ground it leaves. Which pattern and colour comes from the tags and cells of the
// event, so a skill nobody has thought about still looks like something.

import { MOVE_SHOW_MS } from './state';
import type { Cell, Fight, FightEvent, Side } from './types';

export type Pattern = 'swing' | 'sweep' | 'projectile' | 'fireball' | 'burst' | 'spray' | 'rise' | 'area' | 'cells';

export interface Effect {
  pattern: Pattern;
  /** An element tag, or null for none worth a colour. */
  element: string | null;
  side: Side;
  start: number;
  /** The moment of the event. */
  impact: number;
  end: number;
  unitId: number;
  targetId: number | null;
  cells: Cell[];
}

export interface EffectData {
  /** Pattern a skill is drawn with whatever its tags say. */
  overrides: Record<string, Pattern>;
}

/** How long before its moment a shot is in the air, and how long anything lingers after it. */
export const FLIGHT_MS = 220;
export const LINGER_MS = 350;

const ROOT = new Set(['untyped', 'elemental']);

export function patternOf(
  id: string, look: Fight['looks'][string] | undefined, cells: number, apart: number, overrides: EffectData['overrides'],
): Pattern {
  const skill = id.slice(id.lastIndexOf('/') + 1);
  if (Object.hasOwn(overrides, skill)) return overrides[skill];
  const melee = look?.reach.includes('melee') ?? apart <= 1;
  if (cells > 1) return !melee ? 'burst' : look?.kind.includes('spell') ? 'spray' : 'sweep';
  return apart <= 1 ? 'swing' : 'projectile';
}

export const elementOf = (look: Fight['looks'][string] | undefined): string | null =>
  look?.element.find((element) => !ROOT.has(element)) ?? null;

/** Steps between two cells of an odd-r board. */
export function distance(a: Cell, b: Cell): number {
  const q = (cell: Cell) => cell.col - (cell.row - (cell.row & 1)) / 2;
  const dq = q(a) - q(b);
  const dr = a.row - b.row;
  return Math.max(Math.abs(dq), Math.abs(dr), Math.abs(dq + dr));
}

export function buildEffects(fight: Fight, data: EffectData): Effect[] {
  const effects: Effect[] = [];
  const cells = new Map<number, Cell>();
  const sides = new Map<number, Side>();
  const areas = new Map<number, Effect>();
  // The wait of each unit's cast, to be cut short if it is broken off.
  const waiting = new Map<number, Effect>();

  const add = (e: FightEvent, part: Partial<Effect> & { pattern: Pattern }): Effect => {
    const effect: Effect = {
      element: null, side: sides.get(e.unitId!) ?? 'player', start: e.t, impact: e.t, end: e.t + LINGER_MS,
      unitId: e.unitId!, targetId: null, cells: [], ...part,
    };
    effects.push(effect);
    return effect;
  };
  const blow = (e: FightEvent, id: string, targetId: number | null, covered: Cell[]) => {
    const from = cells.get(e.unitId!)!;
    const to = (targetId ? cells.get(targetId) : covered[0]) ?? from;
    const look = fight.looks[id];
    const pattern = patternOf(id, look, covered.length, distance(from, to), data.overrides);
    const flies = pattern === 'projectile' || pattern === 'fireball';
    add(e, {
      pattern, element: elementOf(look), targetId, cells: covered.length > 0 ? covered : [to],
      start: flies ? e.t - FLIGHT_MS : e.t - 100,
    });
    if (covered.length > 1) add(e, { pattern: 'cells', element: elementOf(look), cells: covered });
  };

  for (const e of fight.events) {
    switch (e.type) {
      case 'spawn':
        cells.set(e.unitId!, e.cell!);
        sides.set(e.unitId!, e.side!);
        break;
      case 'move':
      case 'jump':
      case 'mobility':
        cells.set(e.unitId!, e.to!);
        if (e.type !== 'move') add(e, { pattern: 'rise', cells: [e.from!], end: e.t + MOVE_SHOW_MS });
        break;
      case 'basicAttack':
      case 'offHandAttack': {
        const apart = distance(cells.get(e.unitId!)!, cells.get(e.targetId!)!);
        add(e, {
          pattern: apart <= 1 ? 'swing' : 'projectile', element: elementOf(fight.looks['basic']), targetId: e.targetId!,
          cells: [cells.get(e.targetId!)!], start: apart <= 1 ? e.t - 100 : e.t - FLIGHT_MS,
        });
        break;
      }
      case 'castStart': {
        const wait = add(e, {
          pattern: 'cells', element: elementOf(fight.looks[e.skillId!]), cells: e.cells!,
          impact: e.t + e.castMs!, end: e.t + e.castMs!,
        });
        waiting.set(e.unitId!, wait);
        break;
      }
      case 'castInterrupted': {
        const wait = waiting.get(e.unitId!);
        if (wait) wait.end = Math.min(wait.end, e.t);
        break;
      }
      case 'death': {
        const wait = waiting.get(e.unitId!);
        if (wait) wait.end = Math.min(wait.end, e.t);
        break;
      }
      case 'cast':
        blow(e, e.skillId!, e.targetId || null, e.cells ?? []);
        break;
      case 'heal':
      case 'shieldGain':
        add({ ...e, unitId: e.targetId! }, {
          pattern: 'rise', element: e.type === 'heal' ? 'heal' : 'shield', cells: [cells.get(e.targetId!)!],
          end: e.t + 600,
        });
        break;
      case 'areaCreate':
        areas.set(e.areaId!, add(e, {
          pattern: 'area', element: elementOf(fight.looks[e.sourceId!]), cells: e.cells!, end: e.t + e.durationMs!,
        }));
        break;
      case 'areaExpire': {
        const area = areas.get(e.areaId!);
        if (area) area.end = e.t;
        break;
      }
    }
  }
  return effects.sort((a, b) => a.start - b.start);
}

/** The effects under way at t. */
export const activeAt = (effects: readonly Effect[], t: number): Effect[] =>
  effects.filter((effect) => effect.start <= t && t < effect.end);
