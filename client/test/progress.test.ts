import { describe, expect, it } from 'vitest';
import { advance, heard, parts, percent, place } from '../src/app/balance/progress';

describe('the light of a running search', () => {
  it('turns once for every hundred builds the server measured', () => {
    expect([0, 99, 100, 101].map(place)).toEqual([0, 0.99, 0, 0.01]);
  });

  it('starts where the server is, and never passes what it was told', () => {
    let light = heard(null, 99);
    expect(light.shown).toBe(99);
    light = heard(light, 101);
    light = advance(light, 500);
    expect(light.shown).toBe(100);
    expect(advance(light, 5000).shown).toBe(101);
  });

  it('turns at most once a second, keeping its place', () => {
    const light = heard(heard(null, 0), 1234);
    expect(light.shown % 100).toBe(0);
    expect(light.perSecond).toBeLessThanOrEqual(100);
    expect(advance(light, 1000).shown).toBe(1234);
  });

  it('goes on from where it was when a run is taken up again', () => {
    expect(place(advance(heard(heard(null, 100), 101), 1000).shown)).toBe(0.01);
  });

  it('does not go back when an older answer says less', () => {
    const light = heard(heard(null, 250), 200);
    expect(light.target).toBe(250);
    expect(advance(light, 1000).shown).toBe(250);
    expect(advance(heard(light, 251), 1000).shown).toBe(251);
  });
});

describe('the bar of a running search', () => {
  it('is as long as the run is far, shared by who measured', () => {
    expect(parts(526, 1000, 43_220)).toEqual({ filled: 0.526, server: 0.526, mine: 0, team: 0 });
    expect(parts(500, 1000, 50, 30, 20)).toEqual({ filled: 0.5, server: 0.25, mine: 0.15, team: 0.1 });
    for (const builds of [0, 99, 100, 101]) expect(parts(builds, 1000, builds).server).toBeCloseTo(builds / 1000);
    expect(parts(0, 0, 0).filled).toBe(0);
  });

  it('says how far to one place, never rounding up to done', () => {
    expect([percent(0), percent(0.526), percent(0.99999), percent(1)]).toEqual(['0.0%', '52.6%', '99.9%', '100.0%']);
  });
});
