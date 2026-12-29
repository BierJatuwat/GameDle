// Where playback is. Time goes by the wall clock, so that a page that was not drawn for a while comes
// back to where the fight would be by now.

export const SPEEDS = [1, 2, 4] as const;

export class Clock {
  t: number;
  playing = true;
  speed = 1;
  private last: number | null = null;

  constructor(public start = 0, public end = 0) {
    this.t = start;
  }

  tick(now: number): number {
    if (this.playing && this.last !== null) this.t = Math.min(this.end, this.t + (now - this.last) * this.speed);
    this.last = now;
    if (this.t >= this.end) this.playing = false;
    return this.t;
  }

  seek(t: number): void {
    this.t = Math.max(this.start, Math.min(this.end, t));
  }

  /** Playing from the end starts over. */
  toggle(): void {
    if (!this.playing && this.t >= this.end) this.t = this.start;
    this.playing = !this.playing;
  }
}
