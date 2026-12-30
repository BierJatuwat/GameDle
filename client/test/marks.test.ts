import { describe, expect, it } from 'vitest';
import { marksOf } from '../../src/IdleRpg.Web/wwwroot/marks.js';

const looks = { bite: { maxStacks: 2 }, open: { lastsMs: 4000 }, hit: {} };
const cast = (t: number, skillId: string, targetId: number) => ({ t, type: 'cast', unitId: 2, skillId, targetId });

describe('marks the log has no event of', () => {
  it('counts the layers on the same one, up to the most, and starts over on another', () => {
    const marks = marksOf([cast(0, 'bite', 5), cast(10, 'bite', 5), cast(20, 'bite', 5), cast(30, 'bite', 5), cast(40, 'bite', 6)], looks);
    expect(marks.map((m) => [m.targetId, m.count, m.from, m.until])).toEqual(
      [[5, 0, 0, 10], [5, 1, 10, 20], [5, 2, 20, 30], [5, 2, 30, 40], [6, 0, 40, Infinity]]);
  });

  it('leaves a mark only for a use that lands, for as long as the skill says', () => {
    const miss = { t: 100, type: 'miss', unitId: 2, sourceId: 'open', targetId: 5 };
    const marks = marksOf([cast(100, 'open', 5), miss, cast(200, 'open', 5), cast(300, 'hit', 5)], looks);
    expect(marks.map((m) => [m.skillId, m.from, m.until])).toEqual([['open', 200, 4200]]);
  });

  it('ends with the death of the one marked or of the one who marked', () => {
    const events = [cast(0, 'open', 5), cast(0, 'bite', 6), { t: 50, type: 'death', unitId: 5 }, { t: 60, type: 'death', unitId: 2 }];
    expect(marksOf(events, looks).map((m) => m.until)).toEqual([50, 60]);
  });
});
