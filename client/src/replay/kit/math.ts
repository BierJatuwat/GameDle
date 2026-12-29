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

const mixed = new Map<string, string>();

/** The colour `k` of the way from one to another. Meant for a few fixed values of k: each is remembered. */
export function blend(a: string, b: string, k: number): string {
  const key = a + b + k;
  let made = mixed.get(key);
  if (!made) {
    const at = (hex: string, i: number) => parseInt(hex.slice(1 + i * 2, 3 + i * 2), 16);
    made = '#' + [0, 1, 2].map((i) =>
      Math.round(at(a, i) + (at(b, i) - at(a, i)) * k).toString(16).padStart(2, '0')).join('');
    mixed.set(key, made);
  }
  return made;
}

/** Up and back down again over 0 to 1. */
export const swell = (v: number): number => Math.sin(Math.PI * clamp(v));
