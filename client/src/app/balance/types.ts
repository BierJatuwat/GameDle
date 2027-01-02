// results.json as the simulator writes it (docs/balance/leaderboard-format.md), and the runs the web lists.

export const FORMAT = 3;
/** Format 2 is still read: it names a line after its two highest classes, and is of level 100 only. */
export const OLDEST_FORMAT = 2;
export const ANY = 'any';

export interface Rolls { throws: number; min: number; avg: number; max: number; p10: number; p90: number }

export interface Entry {
  line: string;
  build: string;
  stage: number;
  clearMs?: number;
  rank?: number;
  rankMin?: number;
  rankMax?: number;
  companion?: string;
  rolls?: Rolls;
}

export interface Board { preset: string; companion: string; entries: Entry[]; level?: number }

export interface Champion {
  preset: string;
  line: string;
  build: string;
  companion: string;
  stage: number;
  clearMs?: number;
  rolls?: Rolls;
  swingItem?: string;
  swingLow?: number;
  swingHigh?: number;
  level?: number;
  removals?: { kind: string; id: string; stage?: number; change?: number; illegal: boolean; note?: string }[];
}

export interface Card {
  name: string;
  line: string;
  classes: string;
  weapon: string;
  skills: string[];
  passives: string[];
  stats: Record<string, number>;
  items: Record<string, string>;
  /** Since format 3: the levels of every class, and the level of the character. */
  classLevels?: Record<string, number>;
  level?: number;
}

export interface Across { build: string; from: string; companion: string; stages: Record<string, number>; level?: number }
export interface Gain { preset: string; line: string; alone: number; with: number; companion: string; stages: number; level?: number }
export interface Use { kind: string; id: string; line?: string; count: number; share: number }
export interface Watch { kind: string; id: string; detail: string; values?: Record<string, unknown> }

export interface Rules {
  commonSharePercent: number;
  lineUsesPercent: number;
  behindStages: number;
  winsPresets: number;
  winsWithinStages: number;
  fewChoices: number;
  loopCooldownMs?: number;
  loopCooldownPercent?: number;
  loopTimes?: number;
  runawayStages?: number;
}

/** What the things of a run were called when it was made; a run from before this has none. */
export interface Names {
  classes: { id: string; name: string; chart: number }[];
  /** Skills, companions, sets and weapons by id; items by "item:" and their id. */
  things: Record<string, string>;
}

export interface Results {
  names?: Names | null;
  format: number;
  levels?: number[];
  plan?: Record<string, unknown>;
  note: string;
  contentVersion: string;
  size: string;
  seed: number;
  finalFightSeed: number;
  fights: number;
  maxStage: number;
  presets: string[];
  companions: string[];
  lines: string[];
  boards: Board[];
  overall: Board[];
  champions: Champion[];
  builds: Card[];
  cross: Across[];
  profiles: Across[];
  gains: Gain[];
  uses: Use[];
  watchList: Watch[];
  rules: Rules;
  fewChoiceItems: string[];
  drops: { searchStage: number; finalStage: number }[];
  ceilingMeasurements: number;
}

export interface Run {
  id: string;
  size: string;
  seed: number;
  by: string;
  at: string;
  status: 'queued' | 'running' | 'done' | 'failed' | 'cancelled' | 'interrupted';
  dataVersion: string;
  started?: string;
  finished?: string;
  message?: string;
  pinned: boolean;
  progress?: { step: string; done: number; total: number; secondsLeft?: number; builds?: number; rejected?: number };
  position?: number;
  /** Set for a result that was brought in; by is then who asked for it where it was made. */
  importedBy?: string | null;
  stale: boolean;
  mayCancel: boolean;
  mayResume: boolean;
  /** What was asked; a run asked by size alone has none. */
  plan?: import('./plan').Plan | null;
}

export interface RunList {
  ready: boolean;
  threads: number;
  owner: boolean;
  mayImport: boolean;
  sizes: { id: string; minutes: number; allowed: boolean }[];
  runs: Run[];
}

export interface Comparison {
  warnings: string[];
  lines: { preset: string; line: string; before?: number; after?: number; change: number }[];
  entered: { preset: string; line: string; build: string; stage: number }[];
  left: { preset: string; line: string; build: string; stage: number }[];
}

// ---- trying a drafted item (task 46) ----

export interface Check {
  id: string; size: string; by: string; at: string; status: string; message?: string; position?: number;
  progress?: { done: number; total: number }; items: { id: string; name: string }[]; summary?: string;
  outdated: boolean; stale: boolean; mayCancel: boolean;
}
export interface CheckList {
  full: boolean;
  drafts: { id: string; name: string; by: string; at: string }[];
  bases: { id: string; size: string; at: string; stale: boolean }[];
  checks: Check[];
}
export interface CheckChange { stages: number; verdict: string }
export interface CheckAverage { line: string; now: number; putOn?: number; rearranged?: number; after: number; wants: boolean }
export interface CheckLine extends CheckAverage {
  preset: string; change: CheckChange; note?: string; file?: string;
}
export interface CheckResult {
  size: string; items: { id: string; name: string; new: boolean }[]; verdict: string; summary: string; want: number;
  lines: number; warnings: string[]; rules: { mostWantShare: number; bigJump: number }; baseStale: boolean;
  fights: number; blocks: number; elapsedMs: number; threads: number; smallestTrusted: number; skipped: string[];
  byLine: CheckLine[]; averages: CheckAverage[]; byPreset: { preset: string }[];
  newBuilds: { line: string; preset: string; stages: number; control: number; min: number; avg: number; max: number; differences: string[] }[];
  parts: { item: string; verdict: string; meanChange: number; want: number; lines: number }[];
}
