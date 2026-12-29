// The state at a moment of playback, which may run forwards, jump or go back. Before the first moment
// those who are there from the start are already standing.

import { advance, apply, emptyState, type FightState } from './state';
import type { FightEvent } from './types';

export class Playback {
  private state = emptyState();
  private time = -Infinity;

  constructor(private readonly events: readonly FightEvent[]) {}

  at(t: number): FightState {
    if (t < 0) {
      const opening = emptyState();
      for (const e of this.events) if (e.t === 0 && e.type === 'spawn') apply(opening, e);
      return opening;
    }
    if (t < this.time) this.state = emptyState();
    this.time = t;
    return advance(this.state, this.events, t);
  }
}

/** The events with from < t <= to, found without walking the whole log. */
export function between(events: readonly FightEvent[], from: number, to: number): FightEvent[] {
  let low = 0;
  let high = events.length;
  while (low < high) {
    const mid = (low + high) >> 1;
    if (events[mid].t <= from) low = mid + 1;
    else high = mid;
  }
  const found: FightEvent[] = [];
  for (let i = low; i < events.length && events[i].t <= to; i++) found.push(events[i]);
  return found;
}
