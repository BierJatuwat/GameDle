import { readdirSync, readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { activeAt, buildEffects, distance, patternOf, type Effect } from '../src/replay/effects';
import { cellPoint } from '../src/replay/hex';
import { Playback } from '../src/replay/playback';
import { buildTimeline, INTRO_MS, poseAt, WINDUP_MS } from '../src/replay/timeline';
import type { Fight, FightEvent } from '../src/replay/types';

const board = { cols: 7, rows: 8, playerRows: 4 };
const spawn = (unitId: number, col: number, row: number, side: 'player' | 'enemy' = 'player'): FightEvent =>
  ({ t: 0, type: 'spawn', unitId, side, name: `u${unitId}`, cell: { col, row }, facing: 1, hp: 10, maxHp: 10 });
const attack = (t: number, unitId = 1, type = 'basicAttack'): FightEvent => ({ t, type, unitId, targetId: 2, facing: 1 });
const over = (events: FightEvent[], t: number, id = 1) => {
  const timeline = buildTimeline(events, board, 5000);
  return poseAt(timeline, timeline.tracks.get(id)!, t).over;
};

describe('what leads up to an event', () => {
  const two = [spawn(1, 3, 3), spawn(2, 3, 4, 'enemy')];

  it('strikes at the time of its event', () => {
    expect(over([...two, attack(1000)], 1000)).toMatchObject({ name: 'attack', phase: 1, weight: 1 });
    expect(over([...two, attack(1000)], 1000 - WINDUP_MS / 2)).toMatchObject({ phase: 0.5 });
  });

  it('strikes at the first moment of the fight, having wound up before it', () => {
    const events = [...two, attack(0)];
    expect(over(events, 0)).toMatchObject({ name: 'attack', phase: 1 });
    expect(over(events, -WINDUP_MS / 2)).toMatchObject({ phase: 0.5 });
    const timeline = buildTimeline(events, board, 5000);
    expect(timeline.start).toBe(-INTRO_MS);
    expect(poseAt(timeline, timeline.tracks.get(1)!, -INTRO_MS).visible).toBe(true);
  });

  it('winds up over the end of a walk when the blow comes as the unit arrives', () => {
    const events: FightEvent[] = [
      ...two,
      { t: 500, type: 'move', unitId: 1, from: { col: 3, row: 2 }, to: { col: 3, row: 3 }, durationMs: 500, facing: 1 },
      attack(1000),
    ];
    const timeline = buildTimeline(events, board, 5000);
    const during = poseAt(timeline, timeline.tracks.get(1)!, 900);
    expect(during.clip.name).toBe('walk');
    expect(during.over).toMatchObject({ name: 'attack' });
    expect(during.over!.weight).toBeGreaterThan(0);
    expect(poseAt(timeline, timeline.tracks.get(1)!, 1000).over).toMatchObject({ phase: 1, weight: 1 });
    const there = cellPoint({ col: 3, row: 3 }, board);
    expect(poseAt(timeline, timeline.tracks.get(1)!, 1000)).toMatchObject({ x: there.x, z: there.z });
  });

  it('shortens the wind-up of blows that follow close', () => {
    const events = [...two, attack(1000), attack(1100)];
    expect(over(events, 1050)).toMatchObject({ phase: 0.5 });
    expect(over(events, 1100)).toMatchObject({ phase: 1, weight: 1 });
    expect(over(events, 1000)).toMatchObject({ weight: expect.any(Number) });
  });

  it('swings both hands at once, or the other alone', () => {
    expect(over([...two, attack(1000), attack(1000, 1, 'offHandAttack')], 1000)!.name).toBe('dual');
    expect(over([...two, attack(1000, 1, 'offHandAttack')], 1000)!.name).toBe('offHand');
  });

  it('waits through a cast and stops when it is broken off', () => {
    const start: FightEvent = { t: 1000, type: 'castStart', unitId: 1, skillId: 's', castMs: 2000, cells: [], facing: 1 };
    expect(over([...two, start], 2500)!.name).toBe('channel');
    expect(over([...two, start, { t: 1500, type: 'castInterrupted', unitId: 1, skillId: 's' }], 2000)).toBeNull();
  });

  it('has a shot arrive when it hurts', () => {
    const fight = {
      board, looks: {}, events: [spawn(1, 3, 0), spawn(2, 3, 6, 'enemy'), attack(1000)],
    } as unknown as Fight;
    const [shot] = buildEffects(fight, { overrides: {} });
    expect(shot).toMatchObject({ pattern: 'projectile', impact: 1000 });
    expect(shot.start).toBeLessThan(1000);
  });
});

describe('patterns', () => {
  const look = (kind: string[], reach: string[], element: string[] = []) =>
    ({ kind, element, reach, spread: [], classes: [], shape: null, targets: null, effects: [], poses: {} });
  const overrides = { fireball: 'fireball', 'burning-hands': 'spray', cleave: 'sweep' } as const;

  it('goes by the tags and the cells, unless the skill has its own', () => {
    expect(patternOf('fireball', undefined, 7, 3, overrides)).toBe('fireball');
    expect(patternOf('item:x/fireball', undefined, 7, 3, overrides)).toBe('fireball');
    expect(patternOf('?', look(['spell'], ['ranged']), 7, 3, overrides)).toBe('burst');
    expect(patternOf('?', look(['spell'], ['melee']), 3, 1, overrides)).toBe('spray');
    expect(patternOf('?', look(['physical'], ['melee']), 3, 1, overrides)).toBe('sweep');
    expect(patternOf('?', undefined, 1, 1, overrides)).toBe('swing');
    expect(patternOf('constructor', undefined, 1, 4, overrides)).toBe('projectile');
  });

  it('counts cells as the board lies', () => {
    expect(distance({ col: 3, row: 3 }, { col: 3, row: 4 })).toBe(1);
    expect(distance({ col: 0, row: 0 }, { col: 0, row: 4 })).toBe(4);
  });
});

describe('playing and seeking', () => {
  const folder = new URL('./fixtures/', import.meta.url);
  const fights = readdirSync(folder).filter((f) => f.endsWith('.json')).map((file) => ({
    file, events: JSON.parse(readFileSync(new URL(file, folder), 'utf8')).events as FightEvent[],
  }));

  it.each(fights)('$file: a moment looks the same however it is reached', ({ events }) => {
    const end = events[events.length - 1].t;
    const fight = { board, events, looks: {} } as unknown as Fight;
    const played = new Playback(events);
    const timeline = buildTimeline(events, board, end);
    const effects: Effect[] = buildEffects(fight, { overrides: {} });
    const moments: number[] = [];
    for (let t = -INTRO_MS; t <= end; t += 133) moments.push(t);
    const picture = (at: Playback, t: number) => ({
      state: at.at(t),
      poses: [...timeline.tracks.values()].map((track) => poseAt(timeline, track, t)),
      effects: activeAt(effects, t),
    });
    const forwards = moments.map((t) => structuredClone(picture(played, t)));
    const backwards = new Playback(events);
    for (let i = moments.length - 1; i >= 0; i -= 7) {
      expect(picture(backwards, moments[i])).toEqual(forwards[i]);
      expect(picture(new Playback(events), moments[i])).toEqual(forwards[i]);
    }
  });
});
