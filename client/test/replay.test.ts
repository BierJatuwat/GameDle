import { readdirSync, readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import * as ours from '../src/replay/state';
import type { FightEvent } from '../src/replay/types';
// The page the 2D replay has always used.
import * as theirs from '../../src/IdleRpg.Web/wwwroot/replay.js';

const folder = new URL('./fixtures/', import.meta.url);
const fights = readdirSync(folder)
  .filter((file) => file.endsWith('.json'))
  .map((file) => ({ file, events: JSON.parse(readFileSync(new URL(file, folder), 'utf8')).events as FightEvent[] }));

// Facing is the one thing the new state keeps that the old one does not.
const comparable = (state: ReturnType<typeof ours.emptyState>) => ({
  ...state,
  units: new Map([...state.units].map(([id, unit]) => {
    const rest: Partial<ours.UnitState> = { ...unit };
    delete rest.facing;
    return [id, rest];
  })),
});

describe('replay/ draws what replay.js draws', () => {
  it('has real fights to compare over', () => {
    expect(fights.length).toBeGreaterThanOrEqual(3);
  });

  it.each(fights)('$file: the same state after every moment', ({ events }) => {
    const old = theirs.emptyState();
    const now = ours.emptyState();
    for (const t of new Set(events.map((e) => e.t))) {
      theirs.advance(old, events, t);
      ours.advance(now, events, t);
      expect(comparable(now)).toEqual(old);
    }
    expect(now.index).toBe(events.length);
  });

  it.each(fights)('$file: seeking gives what playing gives', ({ events }) => {
    const played = ours.emptyState();
    const end = events[events.length - 1].t;
    for (let t = 0; t <= end; t += 370) {
      ours.advance(played, events, t);
      expect(ours.stateAt(events, t)).toEqual(played);
    }
  });
});
