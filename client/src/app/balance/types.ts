// results.json as the simulator writes it (docs/balance/leaderboard-format.md), and the runs the web lists.

export const FORMAT = 2;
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

export interface Board { preset: string; companion: string; entries: Entry[] }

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
}

export interface Across { build: string; from: string; companion: string; stages: Record<string, number> }
export interface Gain { preset: string; line: string; alone: number; with: number; companion: string; stages: number }
export interface Use { kind: string; id: string; line?: string; count: number; share: number }
export interface Watch { kind: string; id: string; detail: string }

export interface Rules {
  commonSharePercent: number;
  lineUsesPercent: number;
  behindStages: number;
  winsPresets: number;
  winsWithinStages: number;
  fewChoices: number;
}

export interface Results {
  format: number;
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
  progress?: { step: string; done: number; total: number; secondsLeft?: number };
  position?: number;
  stale: boolean;
  mayCancel: boolean;
  mayResume: boolean;
}

export interface RunList {
  ready: boolean;
  threads: number;
  owner: boolean;
  sizes: { id: string; minutes: number; allowed: boolean }[];
  runs: Run[];
}

export interface Comparison {
  warnings: string[];
  lines: { preset: string; line: string; before?: number; after?: number; change: number }[];
  entered: { preset: string; line: string; build: string; stage: number }[];
  left: { preset: string; line: string; build: string; stage: number }[];
}
