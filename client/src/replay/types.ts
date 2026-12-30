// The shapes of what /api/battle and /api/gm/play send back. Only the server works anything out.

export interface Cell {
  col: number;
  row: number;
}

export type Side = 'player' | 'enemy';

/** One entry of the event log. Which of the optional fields it has goes by its type. */
export interface FightEvent {
  t: number;
  type: string;
  unitId?: number;
  targetId?: number;
  side?: Side;
  name?: string;
  cell?: Cell;
  from?: Cell;
  to?: Cell;
  cells?: Cell[];
  facing?: number;
  hp?: number;
  maxHp?: number;
  hpLeft?: number;
  shieldLeft?: number;
  shieldTotal?: number;
  amount?: number;
  absorbed?: number;
  crit?: boolean;
  atkType?: string;
  durationMs?: number;
  castMs?: number;
  skillId?: string;
  sourceId?: string;
  status?: string;
  stat?: string;
  stacks?: number;
  areaId?: number;
  style?: string;
  reason?: string;
  outcome?: string;
  wave?: number;
  count?: number;
  gaugeId?: string;
  useId?: string;
  value?: number;
  max?: number;
}

export interface UnitLook {
  kind: 'character' | 'companion' | 'enemy' | 'summon';
  class: string | null;
  ref: string | null;
  weapon: string | null;
  offHand: string | null;
}

export interface SourceLook {
  kind: string[];
  element: string[];
  spread: string[];
  reach: string[];
  classes: string[];
  shape: string | null;
  targets: 'enemies' | 'allies' | 'self' | null;
  effects: string[];
  /** How long what it leaves behind lasts, and how often its blow can grow; the log has no event of either. */
  lastsMs?: number | null;
  maxStacks?: number | null;
  /** For each unit that used it: how it fought with it. */
  poses: Record<string, 'melee' | 'ranged'>;
}

/** What a unit wears: the slot of each item, and the item that makes a skill of its own go out more than once. */
export interface GearLook {
  worn: Record<string, string>;
  copies: Record<string, string>;
}

export interface Board {
  cols: number;
  rows: number;
  playerRows: number;
}

export interface Fight {
  outcome: string;
  reason: string;
  durationMs: number;
  board: Board;
  events: FightEvent[];
  units: Record<string, UnitLook>;
  looks: Record<string, SourceLook>;
  gear?: Record<string, GearLook>;
  formNames?: Record<string, string>;
  formNamesByUnit?: Record<string, Record<string, string>>;
  counters?: string[];
}
