import { describe, expect, it } from 'vitest';
import { waver } from '../src/scene/mood';
import { layered } from '../src/scene/noise';
import { face } from '../src/scene/stone';
import { Pace } from '../src/ui/quality';

describe('surfaces worked out from noise', () => {
  const make = () => face({ relief: 1, cracks: 0.5, moss: 0.4 }, [0.2, 0.3, 0.1], 32);

  it('come out the same every time', () => {
    expect(make()).toEqual(make());
  });

  it('can be laid side by side', () => {
    for (const v of [0.1, 0.37, 0.9]) {
      expect(layered(8, v * 8, 3, 8, 4)).toBeCloseTo(layered(0, v * 8, 3, 8, 4), 10);
      expect(layered(v * 8, 8, 3, 8, 4)).toBeCloseTo(layered(v * 8, 0, 3, 8, 4), 10);
    }
  });
});

describe('candles', () => {
  it('waver by the time of the fight alone, softly and slowly', () => {
    for (let t = 0; t < 8000; t += 16) {
      expect(waver(t, 2, 0.12)).toBe(waver(t, 2, 0.12));
      expect(Math.abs(waver(t, 2, 0.12) - 1)).toBeLessThanOrEqual(0.12);
      expect(Math.abs(waver(t + 16, 2, 0.12) - waver(t, 2, 0.12))).toBeLessThan(0.02);
    }
    expect(waver(1234, 1, 0)).toBe(1);
  });
});

describe('quality chosen by itself', () => {
  const run = (pace: Pace, from: number, seconds: number, gap: number): number => {
    let now = from;
    while (now < from + seconds * 1000) pace.tell((now += gap), 24);
    return now;
  };

  it('stays at the best while pictures come quickly, and through a short hitch', () => {
    const pace = new Pace();
    let now = run(pace, 0, 10, 16.7);
    now = run(pace, now, 1, 60);
    run(pace, now, 10, 16.7);
    expect(pace.level).toBe('high');
  });

  it('goes down a level at a time while it stays slow, and never up again', () => {
    const pace = new Pace();
    let now = run(pace, 0, 6, 50);
    expect(pace.level).toBe('medium');
    now = run(pace, now, 6, 16.7);
    expect(pace.level).toBe('medium');
    now = run(pace, now, 8, 50);
    expect(pace.level).toBe('low');
    run(pace, now, 60, 8);
    expect(pace.level).toBe('low');
  });

  it('does not take the page being away for slowness', () => {
    const pace = new Pace();
    for (let i = 1; i < 40; i++) pace.tell(i * 1000, 24);
    expect(pace.level).toBe('high');
  });
});
