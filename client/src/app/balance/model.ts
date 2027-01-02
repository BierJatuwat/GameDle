// What the dashboard shows, picked out of a result file. Nothing here works out a score or an order: every
// number and every rank is one the simulator wrote.

import { SLOTS } from './colours';
import { ANY, FORMAT, type Board, type Card, type Entry, type Names, type Results, type Run, type Watch, OLDEST_FORMAT } from './types';

export type Sort = 'avg' | 'min' | 'max';
export type Tab = 'board' | 'compare' | 'trend' | 'whatif' | 'build' | 'runs';

/** What the address holds, so that a link shows the same thing to whoever opens it. */
export interface Filter {
  tab: Tab;
  run: string;
  preset: string;
  companion: string;
  line: string;
  weapon: string;
  sort: Sort;
  build: string;
  /** The lines coloured in the trend, with commas; empty is the lines of one class, '-' is none. */
  picks: string;
  /** The graph of the builder, as builder.ts writes it. */
  chart: string;
}

export const FIRST: Filter = {
  tab: 'board', run: '', preset: '', companion: ANY, line: '', weapon: '', sort: 'avg', build: '', picks: '', chart: '',
};

export function fromAddress(search: string): Filter {
  const asked = new URLSearchParams(search);
  const filter = { ...FIRST };
  for (const key of Object.keys(filter) as (keyof Filter)[]) {
    const value = asked.get(key);
    if (value) (filter as Record<string, string>)[key] = value;
  }
  if (!['board', 'compare', 'trend', 'whatif', 'build', 'runs'].includes(filter.tab)) filter.tab = FIRST.tab;
  if (!['avg', 'min', 'max'].includes(filter.sort)) filter.sort = FIRST.sort;
  return filter;
}

export function toAddress(filter: Filter): string {
  const asked = new URLSearchParams({ view: 'balance' });
  for (const [key, value] of Object.entries(filter)) {
    if (value && value !== FIRST[key as keyof Filter]) asked.set(key, value);
  }
  return `?${asked}`;
}

/** Why a file cannot be shown; null when it can. */
export function unreadable(results: unknown): string | null {
  const r = results as Partial<Results> | null;
  if (!r || typeof r !== 'object' || !Array.isArray(r.champions) || !Array.isArray(r.boards)) return 'ไฟล์ผลเสีย';
  return r.format! >= OLDEST_FORMAT && r.format! <= FORMAT ? null : `ไฟล์ผลเป็นรูปแบบ ${r.format} หน้านี้อ่านรูปแบบ ${FORMAT}`;
}

/** The highest level of a run. Levels are never added together: the page shows one at a time. */
export function atTopLevel(r: Results): Results {
  if (!r.levels || r.levels.length < 2) return r;
  const top = Math.max(...r.levels);
  const only = <T extends { level?: number }>(list: T[]) => list.filter((x) => (x.level ?? 100) === top);
  return {
    ...r, boards: only(r.boards), overall: only(r.overall), champions: only(r.champions), cross: only(r.cross),
    profiles: only(r.profiles), gains: only(r.gains),
  };
}

/** What the reader of a run has to know besides its numbers. */
export function runNotes(r: Results): string[] {
  const notes: string[] = [];
  if (r.format === OLDEST_FORMAT) notes.push('รอบนี้นับสายจากสองอาชีพหลัก');
  if (r.levels && r.levels.length > 1) {
    notes.push(`รอบนี้มีเลเวล ${r.levels.join(', ')} หน้านี้แสดงเลเวล ${Math.max(...r.levels)}`);
  }
  return notes;
}

/** Two runs whose plans differ in nothing but the seed belong to one trend. */
export function samePlan(a: Results, b: Results): boolean {
  const asked = (r: Results) => JSON.stringify({ ...(r.plan ?? { format: r.format, size: r.size }), seed: 0 });
  return asked(a) === asked(b);
}

/** A line is one class or two joined by "+", each called what the run called it. */
export const lineName = (names: Names | null | undefined, line: string): string =>
  line.split('+').map((id) => names?.classes.find((c) => c.id === id)?.name ?? id).join('+');

export const cardOf = (r: Results, build: string): Card | undefined => r.builds.find((b) => b.name === build);

export function boardOf(r: Results, preset: string, companion: string): Board | undefined {
  return companion === ANY
    ? r.overall.find((b) => b.preset === preset)
    : r.boards.find((b) => b.preset === preset && b.companion === companion);
}

export interface Row extends Entry {
  /** The place under the chosen order; undefined for a build shown with its middle values only. */
  place?: number;
  companion: string;
  card?: Card;
}

export function ranking(r: Results, f: Filter): Row[] {
  const board = boardOf(r, f.preset, f.companion);
  if (!board) return [];
  // A run of format 3 ranks by the middle values only, whatever order is asked.
  const place = (e: Entry) => (f.sort === 'min' ? (e.rankMin ?? e.rank) : f.sort === 'max' ? (e.rankMax ?? e.rank) : e.rank);
  return board.entries
    .map((e) => ({ ...e, place: place(e), companion: e.companion ?? board.companion, card: cardOf(r, e.build) }))
    .filter((e) => (!f.line || e.line === f.line) && (!f.weapon || e.card?.weapon === f.weapon))
    // The ranked ones by the simulator's numbers; the rest stay in the order of the file.
    .sort((a, b) => (a.place ?? Number.MAX_SAFE_INTEGER) - (b.place ?? Number.MAX_SAFE_INTEGER));
}

/** The best stage of each line on one board, in the order the file lists the lines. */
export function lineBests(r: Results, preset: string, companion: string): { line: string; stage: number | null }[] {
  const entries = boardOf(r, preset, companion)?.entries ?? [];
  return r.lines.map((line) => ({ line, stage: entries.find((e) => e.line === line)?.stage ?? null }));
}

/** Line by enemy group. */
export function grid(r: Results, companion: string): { line: string; stages: (number | null)[] }[] {
  const boards = r.presets.map((p) => boardOf(r, p, companion)?.entries ?? []);
  return r.lines.map((line) => ({ line, stages: boards.map((b) => b.find((e) => e.line === line)?.stage ?? null) }));
}

export const gains = (r: Results, preset: string) =>
  r.lines.flatMap((line) => r.gains.filter((g) => g.preset === preset && g.line === line));

export function uses(r: Results, kind: string, line: string, most = 15) {
  return r.uses
    .filter((u) => u.kind === kind && (u.line ?? '') === line)
    .slice(0, most)
    .map((u) => ({ ...u, fewChoices: kind === 'item' && r.fewChoiceItems.includes(u.id) }));
}

/** The best stage of each line against one group in each of several runs. */
export function trend(runs: { run: Run; results: Results }[], preset: string) {
  const lines = runs.at(-1)?.results.lines ?? [];
  return lines.map((line) => ({
    line,
    stages: runs.map(
      (x) => x.results.champions.find((c) => c.preset === preset && c.line === line)?.stage ?? null),
  }));
}

/** A build opened: its card, what made it the best of its line here, and every group it was measured against. */
export function detail(r: Results, f: Filter) {
  const card = cardOf(r, f.build);
  if (!card) return null;
  const row = ranking(r, { ...f, line: '', weapon: '' }).find((e) => e.build === f.build);
  const champion = r.champions.find((c) => c.preset === f.preset && c.build === f.build);
  const companion = row?.companion ?? champion?.companion ?? 'none';
  const against = r.profiles.find((p) => p.build === f.build && p.companion === companion)
    ?? r.profiles.find((p) => p.build === f.build);
  return { card, row, champion, companion, against };
}

export function watches(r: Results) {
  const rules = r.rules;
  const said: Record<string, { title: string; rule: string }> = {
    common: {
      title: 'แทบทุกสายใช้',
      rule: `ใช้ใน ${rules.commonSharePercent}% ของสายขึ้นไป (สายนับว่าใช้เมื่อ ${rules.lineUsesPercent}% ของตัวเด่นใช้)`,
    },
    unused: { title: 'ไม่มีตัวเด่นตัวไหนใช้', rule: 'ไม่อยู่ในตัวดีสุดของสายไหนเลย' },
    behind: { title: 'สายที่ตามหลัง', rule: `ด่านเฉลี่ยต่ำกว่าสายนำ ${rules.behindStages} ขึ้นไป` },
    everywhere: {
      title: 'build เดียวดีหลายกลุ่ม',
      rule: `ห่างอันดับหนึ่งไม่เกิน ${rules.winsWithinStages} ด่าน ใน ${rules.winsPresets} กลุ่มขึ้นไป`,
    },
    ceiling: { title: 'ชนเพดานด่าน', rule: `ผ่านด่าน ${r.maxStage} จึงตัดสินด้วยเวลา` },
    loop: {
      title: 'สกิลวนซ้ำ',
      rule: `สกิล cooldown ${(rules.loopCooldownMs ?? 0) / 1000} วิขึ้นไป ใช้ซ้ำเร็วกว่า ${rules.loopCooldownPercent}% ของ cooldown ตั้งแต่ ${rules.loopTimes} ครั้งติด`,
    },
    runaway: { title: 'อันดับหนึ่งทิ้งห่าง', rule: `ห่างอันดับสองของกลุ่มตั้งแต่ ${rules.runawayStages} ด่าน` },
  };
  // A kind this page does not know is still listed, under its own name.
  for (const { kind } of r.watchList) said[kind] ??= { title: kind, rule: '' };
  return Object.keys(said)
    .map((kind) => ({ kind, ...said[kind], items: r.watchList.filter((w) => w.kind === kind) }))
    .filter((group) => group.items.length > 0);
}

export const clear = (ms?: number) => (ms === undefined || ms === null ? '–' : `${(ms / 1000).toFixed(1)} วิ`);

/** What a watched thing says, in Thai, from its values; a kind or a file without them keeps the file's words. */
export function say(w: Watch): string {
  // Two kinds have no values by design: what they say is the same for every one of them.
  if (w.kind === 'unused') return 'ไม่อยู่ในตัวดีสุดของสายไหนเลย';
  if (w.kind === 'ceiling') return 'มีตัวดีสุดที่ผ่านด่านสูงสุด จัดอันดับด้วยเวลาเคลียร์';
  const v = w.values;
  if (!v) return w.detail;
  const seconds = (ms: unknown) => `${(Number(ms) / 1000).toFixed(1)} วิ`;
  switch (w.kind) {
    case 'common': return `ใช้ใน ${v['lines']} จาก ${v['ofLines']} สาย`;
    case 'behind': return `ด่านเฉลี่ยของตัวดีสุด ${v['stage']} ส่วน ${v['bestLine']} ได้ ${v['best']}`;
    case 'everywhere':
      return `ตัวดีสุดของกลุ่ม ${v['first']} ติดระดับบนใน ${(v['groups'] as string[]).length} กลุ่ม: ${(v['groups'] as string[]).join(', ')}`;
    case 'loop':
      return `${v['build']} สู้กับ ${v['preset']}: ใช้ซ้ำ ${v['times']} ครั้งติด ห่างกันเฉลี่ย ${seconds(v['gapMs'])} จาก cooldown ${seconds(v['cooldownMs'])}`;
    case 'runaway': return `อันดับหนึ่งของกลุ่ม ${v['preset']} ห่างอันดับสอง ${v['ahead']} ด่าน`;
    default: return w.detail;
  }
}

/** The name of what is watched: "skill:cleave" is the skill's name, and anything else is its own. */
export function watched(w: Watch, names: (kind: string, id: string) => string): string {
  const at = w.id.indexOf(':');
  return at < 0 ? w.id : names(w.id.slice(0, at), w.id.slice(at + 1));
}

/** The lines the trend colours, eight at most. */
export function picked(f: Filter, lines: string[], classes: string[]): string[] {
  const asked = f.picks === '-' ? [] : f.picks ? f.picks.split(',') : classes;
  return asked.filter((line) => lines.includes(line)).slice(0, SLOTS);
}
