// What the dashboard shows, picked out of a result file. Nothing here works out a score or an order: every
// number and every rank is one the simulator wrote.

import { ANY, FORMAT, type Board, type Card, type Entry, type Results, type Run } from './types';

export type Sort = 'avg' | 'min' | 'max';
export type Tab = 'board' | 'compare' | 'trend' | 'whatif' | 'runs';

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
}

export const FIRST: Filter = {
  tab: 'board', run: '', preset: '', companion: ANY, line: '', weapon: '', sort: 'avg', build: '',
};

export function fromAddress(search: string): Filter {
  const asked = new URLSearchParams(search);
  const filter = { ...FIRST };
  for (const key of Object.keys(filter) as (keyof Filter)[]) {
    const value = asked.get(key);
    if (value) (filter as Record<string, string>)[key] = value;
  }
  if (!['board', 'compare', 'trend', 'whatif', 'runs'].includes(filter.tab)) filter.tab = FIRST.tab;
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
  return r.format === FORMAT ? null : `ไฟล์ผลเป็นรูปแบบ ${r.format} หน้านี้อ่านรูปแบบ ${FORMAT}`;
}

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
  const place = (e: Entry) => (f.sort === 'min' ? e.rankMin : f.sort === 'max' ? e.rankMax : e.rank);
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
  };
  return Object.keys(said)
    .map((kind) => ({ kind, ...said[kind], items: r.watchList.filter((w) => w.kind === kind) }))
    .filter((group) => group.items.length > 0);
}

export const clear = (ms?: number) => (ms === undefined || ms === null ? '–' : `${(ms / 1000).toFixed(1)} วิ`);
