import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { ColourBook, seriesColour, SLOTS } from '../src/app/balance/colours';
import { picked, say, watched, watches, FIRST, fromAddress, toAddress } from '../src/app/balance/model';
import { multiLine, stacked, type Series } from '../src/app/balance/series';
import type { Results, Watch } from '../src/app/balance/types';

const read = (path: string) => JSON.parse(readFileSync(new URL(path, import.meta.url), 'utf8'));
const looks = read('../../data/definitions/looks/looks.json') as { classes: Record<string, { chart: number }> };
const classes = new Map(Object.entries(looks.classes).map(([id, c]) => [id, c.chart]));
const paint = (name: string) => name;

describe('the colour of a series', () => {
  it('is the class\'s own, whatever else is shown and in whatever order', () => {
    const book = new ColourBook();
    const all = book.slots(['Fighter', 'Rogue', 'Cleric'], classes);
    const few = book.slots(['Cleric'], classes);
    expect(few.get('Cleric')).toBe(all.get('Cleric'));
    expect(new ColourBook().slots(['Cleric', 'Rogue'], classes).get('Rogue')).toBe(classes.get('Rogue'));
  });

  it('of anything else is the next free one, kept when the others are filtered away', () => {
    const book = new ColourBook();
    const first = book.slots(['Fighter', 'Fighter+Rogue', 'Rogue+Cleric'], classes);
    expect([first.get('Fighter+Rogue'), first.get('Rogue+Cleric')]).toEqual([6, 7]);
    expect(book.slots(['Rogue+Cleric'], classes).get('Rogue+Cleric')).toBe(7);
  });

  it('is never a ninth, and none is used twice', () => {
    const many = ['Fighter', 'Rogue', 'Sorcerer', 'Cleric', 'Bard', 'a', 'b', 'c', 'd'];
    const given = [...new ColourBook().slots(many, classes).values()];
    expect(given.filter((s) => s !== null).sort()).toEqual(Array.from({ length: SLOTS }, (_, i) => i + 1));
    expect(given.filter((s) => s === null)).toHaveLength(1);
    expect(seriesColour(null)).toBe('chart-rest');
  });

  it('are the eight of the task, in style.css', () => {
    const css = readFileSync(new URL('../../src/IdleRpg.Web/wwwroot/style.css', import.meta.url), 'utf8');
    const set = [...css.matchAll(/--chart-[1-8]: (#[0-9a-f]{6})/g)].map((m) => m[1]);
    expect(set).toEqual(['#338ced', '#e76624', '#00a888', '#d28e05', '#e24d8b', '#0aac23', '#9887ef', '#eb6263']);
  });
});

describe('graphs of several series', () => {
  const series = (n: number): Series[] => Array.from({ length: n }, (_, i) => ({ name: `s${i}`, values: [i, i + 1], slot: i < SLOTS ? i + 1 : null }));

  it('name their series when there is more than one, and at the ends too when there are few', () => {
    for (const draw of [multiLine, stacked]) {
      expect(draw(paint, ['a', 'b'], series(1))['legend']).toBeUndefined();
      expect((draw(paint, ['a', 'b'], series(3))['legend'] as { data: string[] }).data).toEqual(['s0', 's1', 's2']);
    }
    const ends = (n: number) => (multiLine(paint, ['a', 'b'], series(n))['series'] as { endLabel: { show: boolean } }[]).filter((s) => s.endLabel.show);
    expect(ends(4)).toHaveLength(4);
    expect(ends(5)).toHaveLength(0);
  });

  it('draws what has no slot grey and behind, and leaves it out of the legend', () => {
    const drawn = multiLine(paint, ['a', 'b'], series(10));
    expect((drawn['legend'] as { data: string[] }).data).toHaveLength(SLOTS);
    const last = (drawn['series'] as { lineStyle: { color: string; width: number }; z: number }[]).at(-1)!;
    expect([last.lineStyle.color, last.lineStyle.width, last.z]).toEqual(['chart-rest', 1, 2]);
  });

  it('stacks bars with a gap of the ground between the parts', () => {
    const parts = stacked(paint, ['a', 'b'], series(3))['series'] as { stack: string; itemStyle: { borderWidth: number; color: string } }[];
    expect(parts.map((p) => [p.stack, p.itemStyle.borderWidth, p.itemStyle.color]))
      .toEqual([['all', 2, 'chart-1'], ['all', 2, 'chart-2'], ['all', 2, 'chart-3']]);
  });
});

describe('the lines picked for the trend', () => {
  const lines = ['Fighter', 'Rogue', 'Fighter+Rogue'];

  it('are those of one class until others are asked for, and travel in the address', () => {
    expect(picked(FIRST, lines, ['Fighter', 'Rogue', 'Bard'])).toEqual(['Fighter', 'Rogue']);
    const chosen = { ...FIRST, tab: 'trend' as const, picks: 'Fighter+Rogue,Rogue' };
    expect(picked(fromAddress(toAddress(chosen)), lines, ['Fighter'])).toEqual(['Fighter+Rogue', 'Rogue']);
    expect(picked({ ...FIRST, picks: '-' }, lines, ['Fighter'])).toEqual([]);
  });
});

describe('what the watched things say', () => {
  const list = read('./balance/watches.json').watchList as Watch[];
  const by = (kind: string) => say(list.find((w) => w.kind === kind)!);

  it('is Thai made from the values', () => {
    expect(by('common')).toBe('ใช้ใน 4 จาก 5 สาย');
    expect(by('behind')).toBe('ด่านเฉลี่ยของตัวดีสุด 70.5 ส่วน Cleric ได้ 82');
    expect(by('everywhere')).toBe('ตัวดีสุดของกลุ่ม swarm ติดระดับบนใน 2 กลุ่ม: swarm, single');
    expect(by('loop')).toBe('b0001 สู้กับ single: ใช้ซ้ำ 3 ครั้งติด ห่างกันเฉลี่ย 2.5 วิ จาก cooldown 12.0 วิ');
    expect(by('runaway')).toBe('อันดับหนึ่งของกลุ่ม swarm ห่างอันดับสอง 9 ด่าน');
    expect(by('unused')).toBe('ไม่อยู่ในตัวดีสุดของสายไหนเลย');
    expect(by('ceiling')).toMatch(/จัดอันดับด้วยเวลาเคลียร์/);
  });

  it('is the file\'s own words for a kind unknown or a file without values', () => {
    expect(by('something-new')).toBe('words of the file');
    expect(say(list.at(-1)!)).toBe('an older file without values');
  });

  it('lists every kind, the unknown one too, under the name of the thing', () => {
    const file = read('./balance/results.json') as Results;
    const groups = watches({ ...file, watchList: list });
    expect(groups.map((g) => g.kind)).toEqual(['common', 'unused', 'behind', 'everywhere', 'ceiling', 'loop', 'runaway', 'something-new']);
    expect(watched(list[0], (kind, id) => `${kind}/${id}`)).toBe('skill/test-slash');
    expect(watched(list[2], () => 'no')).toBe('Rogue');
  });
});
