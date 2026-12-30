import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import {
  aggregate, FIRST_SPEC, membersOf, missing, readSpec, rowsOf, settle, whyNotBy, whyNotDim, whyNotShape, writeSpec,
  type Spec,
} from '../src/app/balance/builder';
import { grouped } from '../src/app/balance/series';
import type { Results } from '../src/app/balance/types';

const file = JSON.parse(readFileSync(new URL('./balance/results.json', import.meta.url), 'utf8')) as Results;
const spec = (more: Partial<Spec>): Spec => ({ ...FIRST_SPEC, ...more });
const mean = (values: number[]) => Math.round((10 * values.reduce((a, b) => a + b, 0)) / values.length) / 10;

describe('a graph the user puts together', () => {
  it('adds up what the file holds: mean, highest and count', () => {
    for (const how of ['mean', 'max', 'count'] as const) {
      const table = aggregate(file, spec({ how }));
      expect(table.from).toBe(file.champions.length);
      table.split.forEach((line, i) => {
        const stages = file.champions.filter((c) => c.line === line).map((c) => c.stage);
        const expected = how === 'mean' ? mean(stages) : how === 'max' ? Math.max(...stages) : stages.length;
        expect(table.series[0].cells[i]).toEqual({ value: expected, count: stages.length });
      });
    }
  });

  it('splits and colours by the groups of the file, and filters before it counts', () => {
    const preset = file.presets[0];
    const table = aggregate(file, spec({ split: 'class', by: 'preset', filters: { preset } }));
    expect(table.series.map((s) => s.id)).toEqual([preset]);
    const first = table.split[0];
    const stages = file.champions.filter((c) => c.preset === preset && c.line.split('+').includes(first)).map((c) => c.stage);
    expect(table.series[0].cells[0]).toEqual({ value: mean(stages), count: stages.length });
  });

  it('reads the added stages and the shares as the simulator wrote them', () => {
    const gained = aggregate(file, spec({ value: 'gain', how: 'max' }));
    expect(gained.series[0].cells[0].value)
      .toBe(Math.max(...file.gains.filter((g) => g.line === gained.split[0]).map((g) => g.stages)));

    const items = aggregate(file, spec({ value: 'usage', split: 'item' }));
    for (const [i, id] of items.split.entries()) {
      expect(items.series[0].cells[i].value).toBe(file.uses.find((u) => u.kind === 'item' && u.id === id && !u.line)!.share);
    }
    const thing = items.split[0];
    const lines = aggregate(file, spec({ value: 'usage', split: 'line', filters: { item: thing } }));
    lines.split.forEach((line, i) => {
      expect(lines.series[0].cells[i].value)
        .toBe(file.uses.find((u) => u.kind === 'item' && u.id === thing && u.line === line)?.share ?? 0);
    });
  });

  it('refuses what cannot go together, with a reason, and puts a choice from an address right', () => {
    expect(whyNotDim(spec({}), 'stat')).not.toBeNull();
    expect(whyNotDim(spec({ value: 'gain' }), 'item')).not.toBeNull();
    expect(whyNotDim(spec({ value: 'usage' }), 'preset')).not.toBeNull();
    expect(whyNotDim(spec({ value: 'usage', split: 'item' }), 'line')).not.toBeNull();
    expect(whyNotBy(spec({}), 'line')).not.toBeNull();
    expect(whyNotBy(spec({ value: 'usage', split: 'item' }), 'line')).toBeNull();
    expect(whyNotShape(spec({ by: 'preset' }), 'stack')).not.toBeNull();
    expect(whyNotShape(spec({ by: 'preset', how: 'count' }), 'stack')).toBeNull();
    const put = settle(spec({ value: 'usage', split: 'preset', how: 'count', shape: 'stack', filters: { preset: 'x' } }));
    expect([put.split, put.how, put.shape, put.filters]).toEqual(['item', 'mean', 'bar', {}]);
  });

  it('travels in the address and says what the file no longer has', () => {
    const chosen = spec({ by: 'preset', how: 'max', filters: { weapon: '', item: 'gone' }, picks: 'a,b' });
    expect(readSpec(writeSpec(chosen))).toEqual(chosen);
    expect(readSpec('v=nonsense&split=nothing')).toEqual(FIRST_SPEC);
    expect(missing(file, spec({ filters: { item: 'gone', preset: file.presets[0] } }))).toEqual([{ dim: 'item', id: 'gone' }]);
  });

  it('offers only what the result file holds', () => {
    expect(membersOf(file, 'stage', 'line')).toEqual(file.lines.filter((l) => rowsOf(file, 'stage').some((r) => r.in.line![0] === l)));
    expect(membersOf(file, 'stage', 'stat')).toEqual([]);
  });

  it('draws one series in one colour without a legend, and labels its bars', () => {
    const drawn = grouped((name) => name, ['a'], [{ name: 'x', values: [1], slot: 1 }]);
    expect(drawn['legend']).toBeUndefined();
    const only = (drawn['series'] as { itemStyle: { color: string }; label: { show: boolean } }[])[0];
    expect([only.itemStyle.color, only.label.show]).toEqual(['chart-1', true]);
  });
});
