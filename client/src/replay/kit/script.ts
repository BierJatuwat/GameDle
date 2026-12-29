// What a skill's script is, the check that a file of them is well formed, and which script a skill gets.

import type { SourceLook } from '../types';
import { PIECES, TINTS, type Tints } from './pieces';

/**
 * Where a piece is put. land is where the caster ends up when the skill moves it; end is the far end of the
 * cells; chain is each one hit, coming from the one hit before; hits is one for every
 * blow the log tells of, in its order, so that as many fly as there were.
 */
export const ANCHORS = ['caster', 'land', 'target', 'targets', 'cells', 'center', 'end', 'chain', 'hits'] as const;
export type Anchor = (typeof ANCHORS)[number];

export interface Step {
  /** A piece of the stock. */
  p: string;
  on: Anchor;
  /** When it begins, from the moment the blow lands; below 0 is the wind-up. */
  at: number;
  ms: number;
  /** Milliseconds later for each step away from the caster, or for each one hit. */
  stagger?: number;
  /** Milliseconds later for each unit of distance from the caster: what a ring going out reaches. */
  spread?: number;
  size?: number;
  count?: number;
  /** A colour of its own; without it the element's, or the class's. */
  color?: string;
  /** 1 when it goes where the one it is on goes. */
  follow?: number;
  [extra: string]: string | number | undefined;
}

export interface Script {
  /** For any weapon, unless the weapon has its own. */
  any?: Step[];
  melee?: Step[];
  ranged?: Step[];
  /** What the ground it leaves looks like, for as long as it lasts. */
  area?: Step[];
  /** What is seen on whoever it leaves something on, for as long as that lasts; it goes where they go. */
  lasting?: Step[];
  /** Milliseconds from one cell to the next as they light. */
  ripple?: number;
}

/** Where on a body an item is worn: how high, how far to the right and how far in front. */
export interface Slot {
  y: number;
  side: number;
  front: number;
  /** How much higher its tip is, for what flies from there. */
  tip?: number;
}

export interface Scripts {
  note?: string;
  classColors: Record<string, string>;
  tints: Tints;
  /** By the slot of the item; `body` is for a set and for any slot not named. */
  slots: Record<string, Slot>;
  /** What a status looks like on whoever has it, by its id. */
  statuses: Record<string, Step[]>;
  /** Scripts for what has none of its own, by the kind of thing it does. */
  generic: Record<string, Script>;
  skills: Record<string, Script>;
  /** For what an item or a set does that is no skill, by the name it has in the log. */
  items: Record<string, Script>;
}

/** Every kind the choice below can come to. */
export const GENERIC_KINDS = [
  'basic-melee', 'basic-ranged', 'strike', 'sweep', 'shot', 'blast', 'line', 'cone', 'chain', 'hex', 'area',
  'heal', 'shield', 'buff', 'summon', 'move',
] as const;
export type GenericKind = (typeof GENERIC_KINDS)[number];

/** The kinds that help, or only move: none of them may look like a blow. */
export const HELPING: GenericKind[] = ['heal', 'shield', 'buff', 'summon', 'move'];

/** Which plain script suits a skill, by what it aims at and what it does. */
export function genericKind(look: SourceLook | undefined, pose: 'melee' | 'ranged'): GenericKind {
  const effects = look?.effects ?? [];
  const does = (effect: string) => effects.includes(effect);
  const harms = does('damage') && look?.targets !== 'allies' && look?.targets !== 'self';
  if (!harms) {
    if (does('summon')) return 'summon';
    if (does('heal')) return 'heal';
    if (does('shield')) return 'shield';
    if (does('buff')) return 'buff';
    if (does('area')) return 'area';
    if (does('debuff') || does('status')) return 'hex';
    if (does('move')) return 'move';
    return 'buff';
  }
  const far = pose === 'ranged' || (look?.reach.includes('ranged') ?? false);
  switch (look?.shape) {
    case 'chain': return 'chain';
    case 'line':
    case 'wall': return 'line';
    // A weapon swung over several cells is a sweep; magic over them bursts.
    case 'cone': return far || look.kind.includes('spell') ? 'cone' : 'sweep';
    case 'circle': return far || look.kind.includes('spell') ? 'blast' : 'sweep';
    default: return far ? 'shot' : 'strike';
  }
}

/** The steps of a skill for the weapon it was used with, or null when nobody has written any. */
export function stepsFor(script: Script | undefined, pose: 'melee' | 'ranged'): Step[] | null {
  return script?.[pose] ?? script?.any ?? null;
}

/** Everything wrong with a file of scripts, said so that it can be put right; empty when it is well formed. */
export function problems(file: Scripts): string[] {
  const found: string[] = [];
  const colour = /^#[0-9a-f]{6}$/i;
  for (const [name, color] of Object.entries(file.classColors ?? {})) {
    if (!colour.test(color)) found.push(`classColors.${name}: not a #rrggbb colour`);
  }
  for (const name of TINTS) {
    if (!colour.test(file.tints?.[name] ?? '')) found.push(`tints.${name}: missing or not a #rrggbb colour`);
  }
  for (const name of new Set(['body', ...Object.keys(file.slots ?? {})])) {
    const slot: Slot | undefined = file.slots?.[name];
    if (![slot?.y, slot?.side, slot?.front].every(Number.isFinite)) found.push(`slots.${name}: needs y, side and front`);
  }
  for (const kind of GENERIC_KINDS) {
    if (!file.generic?.[kind]?.any) found.push(`generic.${kind}: missing`);
  }
  const check = (steps: readonly Step[], where: string): void => steps.forEach((step, i) => {
    const at = `${where}[${i}]`;
    if (!Object.hasOwn(PIECES, step.p)) found.push(`${at}: there is no piece "${step.p}"`);
    if (!ANCHORS.includes(step.on)) found.push(`${at}: there is no place "${step.on}"`);
    if (!Number.isInteger(step.at)) found.push(`${at}: "at" must be whole milliseconds`);
    if (!Number.isInteger(step.ms) || step.ms <= 0) found.push(`${at}: "ms" must be above 0`);
    if (step.color !== undefined && !colour.test(step.color)) found.push(`${at}: not a #rrggbb colour`);
  });
  for (const [id, steps] of Object.entries(file.statuses ?? {})) check(steps, `statuses.${id}`);
  for (const [group, scripts] of [['generic', file.generic], ['skills', file.skills], ['items', file.items]] as const) {
    for (const [id, script] of Object.entries(scripts ?? {})) {
      const where = `${group}.${id}`;
      for (const key of Object.keys(script)) {
        if (!['any', 'melee', 'ranged', 'area', 'lasting', 'ripple'].includes(key)) found.push(`${where}.${key}: not a part`);
      }
      if (!script.any && !(script.melee && script.ranged)) found.push(`${where}: needs "any", or melee and ranged`);
      for (const part of ['any', 'melee', 'ranged', 'area', 'lasting'] as const) check(script[part] ?? [], `${where}.${part}`);
    }
  }
  return found;
}
