import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import {
  detail, FIRST, fromAddress, gains, grid, lineBests, ranking, toAddress, unreadable, uses, watches,
} from '../src/app/balance/model';
import type { Results } from '../src/app/balance/types';

// Cut from a real run by tools/trim-results.mjs.
const file = JSON.parse(readFileSync(new URL('./balance/results.json', import.meta.url), 'utf8')) as Results;
const filter = { ...FIRST, preset: file.presets[0] };

describe('the balance dashboard', () => {
  it('reads the format the simulator writes and no other', () => {
    expect(unreadable(file)).toBeNull();
    // Task 53: files of format 2 and 3 are both read.
    expect(unreadable({ ...file, format: 3 })).toBeNull();
    expect(unreadable({ ...file, format: 1 })).toContain('1');
    expect(unreadable({})).not.toBeNull();
    expect(unreadable(null)).not.toBeNull();
  });

  it('keeps the filters in the address', () => {
    const chosen = { ...filter, tab: 'trend' as const, line: 'Cleric', sort: 'min' as const };
    expect(fromAddress(toAddress(chosen))).toEqual(chosen);
    expect(toAddress(FIRST)).toBe('?view=balance');
    expect(fromAddress('?view=balance&tab=x&sort=y')).toEqual(FIRST);
  });

  it('shows the places and the numbers of the file under each order', () => {
    const board = file.overall.find((b) => b.preset === filter.preset)!;
    for (const [sort, key] of [['avg', 'rank'], ['min', 'rankMin'], ['max', 'rankMax']] as const) {
      const rows = ranking(file, { ...filter, sort });
      expect(rows.length).toBe(board.entries.length);
      expect(rows.map((r) => r.place)).toEqual(rows.map((_, i) => i + 1));
      for (const row of rows) {
        const written = board.entries.find((e) => e.build === row.build)!;
        expect(row.place).toBe(written[key]);
        expect([row.stage, row.clearMs, row.rolls]).toEqual([written.stage, written.clearMs, written.rolls]);
      }
    }
  });

  it('narrows by line and weapon without numbering again', () => {
    const row = ranking(file, filter).at(-1)!;
    const one = ranking(file, { ...filter, line: row.line, weapon: row.card!.weapon });
    expect(one.map((r) => [r.build, r.place])).toEqual([[row.build, row.place]]);
  });

  it('takes each line, group and companion gain from the boards', () => {
    const table = grid(file, 'none');
    file.presets.forEach((preset, i) => {
      const entries = file.boards.find((b) => b.preset === preset && b.companion === 'none')!.entries;
      for (const { line, stage } of lineBests(file, preset, 'none')) {
        expect(stage).toBe(entries.find((e) => e.line === line)?.stage ?? null);
        expect(table.find((g) => g.line === line)!.stages[i]).toBe(stage);
      }
      for (const gain of gains(file, preset)) {
        expect(file.gains).toContain(gain);
      }
    });
  });

  it('opens a build with what it was measured against', () => {
    const champion = file.champions.find((c) => c.preset === filter.preset)!;
    const opened = detail(file, { ...filter, build: champion.build })!;
    expect(opened.card.name).toBe(champion.build);
    expect(Object.keys(opened.against!.stages).sort()).toEqual([...file.presets].sort());
    expect(opened.champion!.swingItem).toBe(champion.swingItem);
    expect(detail(file, { ...filter, build: 'nothing' })).toBeNull();
  });

  it('labels slots with little to choose and states each rule of the watch list', () => {
    const items = uses(file, 'item', '', 100);
    expect(items.filter((u) => u.fewChoices).map((u) => u.id).sort())
      .toEqual(items.filter((u) => file.fewChoiceItems.includes(u.id)).map((u) => u.id).sort());
    const groups = watches(file);
    expect(groups.flatMap((g) => g.items).length).toBe(file.watchList.length);
    expect(groups.every((g) => g.rule.length > 0)).toBe(true);
  });
});
