import { describe, expect, it } from 'vitest';
import { Clock } from '../src/ui/clock';
import { keepOn, typing, Windows } from '../src/ui/windows';

const wide = { width: 1280, height: 720 };
const narrow = { width: 390, height: 800 };

const store = () => {
  const held = new Map<string, string>();
  return { getItem: (key: string) => held.get(key) ?? null, setItem: (key: string, value: string) => void held.set(key, value) };
};

describe('the clock', () => {
  it('keeps to the wall clock, at the speed chosen, however long between frames', () => {
    const clock = new Clock(-800, 10_000);
    clock.tick(0);
    expect(clock.tick(100)).toBe(-700);
    clock.speed = 4;
    expect(clock.tick(200)).toBe(-300);
    // A page that was hidden comes back where the fight has got to.
    expect(clock.tick(2200)).toBe(7700);
    expect(clock.tick(99_000)).toBe(10_000);
    expect(clock.playing).toBe(false);
    clock.toggle();
    expect(clock.t).toBe(-800);
  });

  it('stays put while paused', () => {
    const clock = new Clock(0, 5000);
    clock.tick(0);
    clock.toggle();
    expect(clock.tick(1000)).toBe(0);
    clock.seek(9999);
    expect(clock.t).toBe(5000);
  });
});

describe('floating windows', () => {
  it('puts the one asked for on top and remembers where each was', () => {
    const kept = store();
    const windows = new Windows(() => kept);
    windows.open('status', wide);
    windows.open('log', wide);
    expect(windows.top()).toBe('log');
    windows.front('status');
    expect(windows.top()).toBe('status');
    windows.move('status', 5000, -40, { width: 320, height: 200 }, wide);
    const again = new Windows(() => kept);
    expect(again.all.status).toMatchObject({ open: true, x: 960, y: 0 });
    expect(again.top()).toBe('status');
  });

  it('toggles by its key: opens, raises, then closes', () => {
    const windows = new Windows(() => null);
    windows.toggle('status', wide);
    windows.toggle('log', wide);
    windows.toggle('status', wide);
    expect(windows.top()).toBe('status');
    expect(windows.all.log.open).toBe(true);
    windows.toggle('status', wide);
    expect(windows.all.status.open).toBe(false);
  });

  it('shows one at a time on a narrow screen', () => {
    const windows = new Windows(() => null);
    windows.open('status', narrow);
    windows.open('log', narrow);
    expect(windows.all.status.open).toBe(false);
    expect(windows.all.log.open).toBe(true);
  });

  it('works without storage, or with one that refuses or holds nonsense', () => {
    const refusing = () => {
      throw new Error('denied');
    };
    for (const source of [refusing, () => ({ getItem: () => '{"status":{"x":"far"}', setItem: refusing })]) {
      const windows = new Windows(source);
      windows.open('status', wide);
      expect(windows.all.status).toMatchObject({ open: true, x: 12 });
    }
  });

  it('pulls a window back onto a smaller screen', () => {
    expect(keepOn(900, 600, { width: 320, height: 200 }, { width: 800, height: 600 })).toEqual({ x: 480, y: 400 });
  });

  it('leaves keys typed into a field alone', () => {
    const element = (tagName: string, type?: string) => ({ tagName, type }) as unknown as EventTarget;
    expect(typing(element('INPUT', 'text'))).toBe(true);
    expect(typing(element('TEXTAREA'))).toBe(true);
    expect(typing(element('INPUT', 'range'))).toBe(false);
    expect(typing(element('BODY'))).toBe(false);
  });
});
