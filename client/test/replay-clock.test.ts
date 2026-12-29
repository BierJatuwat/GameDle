import { describe, expect, it } from 'vitest';
// The clock of the replay page.
import { ReplayClock } from '../../src/IdleRpg.Web/wwwroot/replay-clock.js';

const fight = (lead = 0, tail = 0) => {
  const clock = new ReplayClock();
  clock.room(lead, tail);
  clock.begin(10_000);
  return clock;
};

describe('the clock of the replay page', () => {
  it('plays a 2D fight from 0 to its end and stops', () => {
    const clock = fight();
    clock.speed = 4;
    clock.tick(1000);
    expect(clock.t).toBe(4000);
    clock.tick(5000);
    expect([clock.t, clock.playing, clock.done]).toEqual([10_000, false, true]);
  });

  it('shows 0.0 while the armies stand ready, and the end while the last one falls', () => {
    const clock = fight(800, 2700);
    clock.tick(300);
    expect([clock.t, clock.shown, clock.playing]).toEqual([-500, 0, true]);
    clock.tick(10_600);
    // Over: the result is out and the button says play, but the scene goes on.
    expect([clock.t, clock.shown, clock.playing, clock.done]).toEqual([10_100, 10_000, false, true]);
    clock.tick(9000);
    expect(clock.t).toBe(12_700);
  });

  it('stands ready again when played from the start or after the end, not when merely going on', () => {
    const clock = fight(800, 2700);
    clock.toggle();
    clock.seek(0);
    expect(clock.t).toBe(0);
    clock.toggle();
    expect([clock.t, clock.playing]).toEqual([-800, true]);
    clock.toggle();
    clock.seek(5000);
    clock.toggle();
    expect(clock.t).toBe(5000);
    clock.seek(10_000);
    clock.tick(1);
    clock.toggle();
    expect([clock.t, clock.playing]).toEqual([-800, true]);
  });

  it('keeps time, speed and playing when the scene is changed in the middle', () => {
    for (const playing of [true, false]) {
      const clock = fight();
      clock.speed = 2;
      clock.tick(1500);
      clock.playing = playing;
      clock.room(800, 2700);
      expect([clock.t, clock.speed, clock.playing]).toEqual([3000, 2, playing]);
      clock.room(0, 0);
      expect([clock.t, clock.speed, clock.playing]).toEqual([3000, 2, playing]);
    }
  });

  it('comes back into the fight when the scene around it goes', () => {
    const clock = fight(800, 2700);
    clock.room(0, 0);
    expect(clock.t).toBe(0);
    clock.room(800, 2700);
    clock.seek(10_000);
    clock.tick(500);
    clock.room(0, 0);
    expect(clock.t).toBe(10_000);
  });

  it('goes to just before an event and plays from there', () => {
    const clock = fight(500, 2700);
    clock.toggle();
    clock.approach(4000, 800);
    expect([clock.t, clock.playing]).toEqual([3200, true]);
    clock.approach(100, 800);
    expect([clock.t, clock.shown]).toEqual([-500, 0]);
    clock.approach(10_000, 800);
    expect([clock.t, clock.playing]).toEqual([9200, true]);
  });

  it('stays put while paused', () => {
    const clock = fight();
    clock.toggle();
    clock.tick(1000);
    expect(clock.t).toBe(0);
  });
});
