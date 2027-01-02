import { describe, expect, it } from 'vitest';
import {
  atLevel, classLevels, detail, FIRST, fromAddress, growth, grown, ranking, removalRows, toAddress,
} from '../src/app/balance/model';
import { cautions, duration, latestOnly, shapeOf, summary, toggled, type Plan, type PlanOptions } from '../src/app/balance/plan';
import { about, moved, type ImpactResults } from '../src/app/balance/impact';
import type { Card, Champion, Results } from '../src/app/balance/types';

const plan: Plan = {
  classes: ['a', 'b'], maxClasses: 3, levels: [100], presets: ['x', 'y', 'z'], companions: ['p'],
  perLine: 330, minAvgMax: true, removal: true, seed: 1,
};
const options: PlanOptions = {
  classes: ['a', 'b'], presets: ['x', 'y', 'z'], companions: ['p'], levels: [], perLines: [70, 330, 1000],
  maxSeed: 100000, ownerAbove: 7200,
  shapes: [{ id: 'standard', name: 'มาตรฐาน', when: '', plan, seconds: 60 }],
};

describe('the run page', () => {
  it('names a ready plan whatever the seed, and any other choice as one of your own', () => {
    expect(shapeOf({ ...plan, seed: 9 }, options.shapes)).toBe('standard');
    expect(shapeOf({ ...plan, perLine: 70 }, options.shapes)).toBe('');
  });

  it('keeps at least one thing chosen, in the order of the game', () => {
    expect(toggled(['b'], 'a', ['a', 'b', 'c'])).toEqual(['a', 'b']);
    expect(toggled(['a', 'b'], 'a', ['a', 'b'])).toEqual(['b']);
    expect(toggled(['a'], 'a', ['a', 'b'])).toEqual(['a']);
  });

  it('warns where a result would not decide much', () => {
    expect(cautions(plan, options)).toEqual([]);
    expect(cautions({ ...plan, perLine: 70 }, options)[0]).toContain('หยาบ');
    expect(cautions({ ...plan, presets: ['x'] }, options)).toHaveLength(1);
  });

  it('says a plan and a time in short', () => {
    expect(summary(plan, options)).toContain('330 ต่อสาย');
    expect(summary({ ...plan, maxClasses: 0 }, options)).toContain('ไม่จำกัด');
    expect([duration(20), duration(600), duration(7200), duration(5400)])
      .toEqual(['20 วินาที', '10 นาที', '2 ชม.', '1 ชม. 30 นาที']);
  });

  it('shows the answer to the last choice only, however late an older one comes', async () => {
    const waiting: ((n: number) => void)[] = [];
    const shown: number[] = [];
    const ask = latestOnly<number, number>(() => new Promise((done) => waiting.push(done)), (n) => shown.push(n), () => {});
    const all = Array.from({ length: 10 }, (_, i) => ask(i));
    // The last is answered first, and the nine before it after it.
    for (let i = 9; i >= 0; i--) waiting[i](i);
    await Promise.all(all);
    expect(shown).toEqual([9]);
  });
});

const file = JSON.parse(
  (await import('node:fs')).readFileSync(new URL('./balance/results.json', import.meta.url), 'utf8')) as Results;
const preset = file.presets[0];

describe('the ranking by classes and levels', () => {
  const card = (classes: string, more: Partial<Card> = {}) => ({ classes, ...more }) as Card;

  it('reads the levels of every class, from a file of either format', () => {
    const said = [{ id: 'Cleric', levels: 5 }, { id: 'Bard', levels: 4 }, { id: 'Rogue', levels: 1 }];
    expect(classLevels(card('Bard 4 / Cleric 5 / Rogue 1'))).toEqual(said);
    expect(classLevels(card('', { classLevels: { Rogue: 1, Bard: 4, Cleric: 5 } }))).toEqual(said);
  });

  it('filters by the number of classes and by a class, and keeps both in the address', () => {
    const chosen = { ...FIRST, preset, count: '2', cls: 'Bard', level: '50', grow: 'Bard' };
    expect(fromAddress(toAddress(chosen))).toEqual(chosen);
    const rows = ranking(file, { ...FIRST, preset, count: '2', cls: 'Bard' });
    for (const row of rows) {
      const ids = classLevels(row.card!).map((c) => c.id);
      expect([ids.length, ids.includes('Bard')]).toEqual([2, true]);
    }
    const all = ranking(file, { ...FIRST, preset });
    expect(rows.length).toBe(all.filter((r) => {
      const ids = classLevels(r.card!).map((c) => c.id);
      return ids.length === 2 && ids.includes('Bard');
    }).length);
  });

  const levelled: Results = {
    ...file, levels: [10, 100],
    boards: file.boards.flatMap((b) => [{ ...b, level: 100 }, { ...b, level: 10, entries: b.entries.slice(0, 1) }]),
    overall: file.overall.flatMap((b) => [{ ...b, level: 100 }, { ...b, level: 10, entries: b.entries.slice(0, 1) }]),
  };

  it('shows one level at a time, the highest unless another is asked', () => {
    expect(atLevel(levelled).overall.every((b) => b.level === 100)).toBe(true);
    expect(atLevel(levelled, '10').overall.every((b) => b.level === 10)).toBe(true);
    expect(atLevel(levelled, '11').overall.every((b) => b.level === 100)).toBe(true);
  });

  it('draws the first five lines over levels until others are chosen', () => {
    const rows = growth(levelled, preset, 'any');
    expect(rows.map((r) => r.line)).toEqual(file.lines);
    expect(rows.every((r) => r.stages.length === 2)).toBe(true);
    const ranked = ranking(file, { ...FIRST, preset }).map((r) => r.line);
    expect(grown(FIRST, ranked, file.lines)).toEqual([...new Set(ranked)].slice(0, 5));
    expect(grown({ ...FIRST, grow: '-' }, ranked, file.lines)).toEqual([]);
    expect(grown({ ...FIRST, grow: ranked[0] }, ranked, file.lines)).toEqual([ranked[0]]);
  });

  it('lists what a champion loses, the biggest fall first and the unmeasured last', () => {
    const champion = { removals: [
      { kind: 'skill', id: 'a', stage: 9, change: 1, illegal: false },
      { kind: 'item', id: 'b', illegal: true, note: 'x' },
      { kind: 'item', id: 'c', stage: 4, change: 6, illegal: false },
    ] } as unknown as Champion;
    expect(removalRows(champion).map((r) => r.id)).toEqual(['c', 'a', 'b']);
    expect(removalRows(undefined)).toEqual([]);
    expect(detail(file, { ...FIRST, preset, build: 'nothing' })).toBeNull();
  });
});

describe('the impact check', () => {
  const row = (line: string, change: number | null, preset = 'x') =>
    ({ level: 100, preset, line, before: 10, after: change === null ? null : 10 + change, change });
  const result: ImpactResults = {
    format: 1, note: 'n', sameData: false, sameCode: true, levels: [100], presets: ['x', 'y'], gonePresets: [],
    rows: [row('a', -2), row('b', -9), row('c', 3), row('d', 0), row('e', null), row('a', 0, 'y')], illegal: [],
  };

  it('lists what rose and fell of each level and group, the biggest first', () => {
    const [group, ...rest] = moved(result);
    expect(rest).toEqual([]);
    expect([group.up.map((r) => r.line), group.down.map((r) => r.line)]).toEqual([['c'], ['b', 'a']]);
  });

  it('says that an old build is all it can tell of, and when nothing changed', () => {
    expect(about(result)).toEqual(['n']);
    expect(about({ ...result, sameData: true, sameCode: false })[1]).toContain('โค้ดต่าง');
    expect(about({ ...result, sameData: true, sameCode: true })[1]).toContain('ไม่มีอะไรเปลี่ยน');
  });
});
