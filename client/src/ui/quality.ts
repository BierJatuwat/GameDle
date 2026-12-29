// How much is done for looks: as the player last chose, or by itself. By itself it starts at the best and
// goes down a level whenever pictures have come slowly for a while; it never goes back up during a visit,
// so that the picture does not keep changing.

import type { Quality } from '../scene/mood';

export type Choice = 'auto' | Quality;
export const CHOICES: readonly Choice[] = ['auto', 'high', 'medium', 'low'];

export function choiceFirst(): Choice {
  try {
    const kept = window.localStorage.getItem('quality') as Choice | null;
    if (kept && CHOICES.includes(kept)) return kept;
  } catch {
    // Nothing kept.
  }
  return 'auto';
}

export function keepChoice(choice: Choice): void {
  try {
    window.localStorage.setItem('quality', choice);
  } catch {
    // Not kept; it still works until the page is closed.
  }
}

/** How long it has to have been slow, and how long after a change before looking again. */
const WATCH_MS = 3000;
const REST_MS = 2000;
/** A picture that took longer than this to follow the last says nothing: the page was away. */
const AWAY_MS = 400;

export class Pace {
  level: Quality = 'high';
  private last = -1;
  private since = -1;
  private pictures = 0;
  private slow = 0;

  /** Told when each picture is drawn; `slowMs` is the longest there should be between two. */
  tell(now: number, slowMs: number): Quality {
    const gap = now - this.last;
    const first = this.last < 0;
    this.last = now;
    if (first || gap > AWAY_MS) {
      this.start(now + (first ? REST_MS : 0));
      return this.level;
    }
    if (now < this.since) return this.level;
    this.pictures++;
    if (gap > slowMs) this.slow++;
    if (now - this.since < WATCH_MS) return this.level;
    if (this.slow > this.pictures * 0.6 && this.level !== 'low') {
      this.level = this.level === 'high' ? 'medium' : 'low';
      this.start(now + REST_MS);
    } else {
      this.start(now);
    }
    return this.level;
  }

  private start(at: number): void {
    this.since = at;
    this.pictures = this.slow = 0;
  }
}
