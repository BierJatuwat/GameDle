// The one clock of the replay page, whichever way the board is drawn. The fight runs from 0 to its
// duration; the 3D scene has room before that, while the armies stand ready, and after it, while the last
// to fall goes down. Neither is time of the fight, so what the page shows stays within 0 and the duration.

export class ReplayClock {
  t = 0;
  playing = false;
  speed = 1;
  duration = 0;
  #lead = 0;
  #tail = 0;

  /** The time of the fight. */
  get shown() {
    return Math.max(0, Math.min(this.duration, this.t));
  }

  get done() {
    return this.t >= this.duration;
  }

  /** A new fight, playing from its start. */
  begin(duration) {
    this.duration = duration;
    this.playing = true;
    this.restart();
  }

  /** How long the scene goes on before and after the fight. The time of the fight stays where it is. */
  room(lead, tail) {
    this.#lead = lead;
    this.#tail = tail;
    this.t = Math.max(0 - lead, Math.min(this.duration + tail, this.t));
  }

  restart() {
    this.t = 0 - this.#lead;
  }

  seek(t) {
    this.t = Math.max(0, Math.min(this.duration, t));
  }

  /** Plays from a moment before `t`, so that what leads up to it is seen; before the fight, if there is room. */
  approach(t, before) {
    this.t = Math.max(0 - this.#lead, Math.min(this.duration, t) - before);
    this.playing = true;
  }

  /** Playing from the start, or again from the end, has the armies stand ready first. */
  toggle() {
    if (!this.playing && (this.done || this.t === 0)) this.restart();
    this.playing = !this.playing;
  }

  /** `ms` of the wall clock have gone by. */
  tick(ms) {
    // Once the fight is over it is not playing any more, but the scene still comes to rest.
    if (!this.playing && !this.done) return;
    this.t = Math.min(this.duration + this.#tail, this.t + ms * this.speed);
    if (this.done) this.playing = false;
  }
}
