export const clamp = (v: number, low = 0, high = 1): number => Math.max(low, Math.min(high, v));

/** How far t is from a to b, held between 0 and 1. */
export const part = (t: number, a: number, b: number): number => (b > a ? clamp((t - a) / (b - a)) : t >= b ? 1 : 0);

export const easeOut = (v: number): number => 1 - (1 - v) ** 3;
export const easeIn = (v: number): number => v ** 3;

/** A number from 0 to 1 that is always the same for the same index. */
export function noise(index: number): number {
  const s = Math.sin(index * 91.17 + 3.3) * 4375.85;
  return s - Math.floor(s);
}

/** Up and back down again over 0 to 1. */
export const swell = (v: number): number => Math.sin(Math.PI * clamp(v));
