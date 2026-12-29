// Noise worked out in whole numbers, so that a surface made from it comes out the same on every machine and
// every time. All of it wraps round, for pictures that are laid side by side.

/** 0 to 1 for a point of a grid. */
export function hash(x: number, y: number, seed: number): number {
  let h = Math.imul(x, 0x27d4eb2d) ^ Math.imul(y, 0x165667b1) ^ Math.imul(seed + 1, 0x9e3779b1);
  h = Math.imul(h ^ (h >>> 15), 0x85ebca6b);
  h = Math.imul(h ^ (h >>> 13), 0xc2b2ae35);
  return ((h ^ (h >>> 16)) >>> 0) / 4294967296;
}

const mod = (v: number, n: number): number => ((v % n) + n) % n;
const ease = (v: number): number => v * v * (3 - 2 * v);

/** Smooth noise, 0 to 1, that starts over every `wrap` steps. */
export function smooth(x: number, y: number, seed: number, wrap: number): number {
  const ix = Math.floor(x);
  const iy = Math.floor(y);
  const fx = ease(x - ix);
  const fy = ease(y - iy);
  const [x0, x1, y0, y1] = [mod(ix, wrap), mod(ix + 1, wrap), mod(iy, wrap), mod(iy + 1, wrap)];
  const top = hash(x0, y0, seed) * (1 - fx) + hash(x1, y0, seed) * fx;
  const low = hash(x0, y1, seed) * (1 - fx) + hash(x1, y1, seed) * fx;
  return top * (1 - fy) + low * fy;
}

/** Several sizes of smooth noise laid over one another, 0 to 1 and mostly around the middle. */
export function layered(x: number, y: number, seed: number, wrap: number, layers: number): number {
  let sum = 0;
  let share = 0.5;
  let size = 1;
  for (let i = 0; i < layers; i++) {
    sum += share * smooth(x * size, y * size, seed + i * 17, wrap * size);
    share /= 2;
    size *= 2;
  }
  return sum / (1 - share * 2);
}

/** How far a point is from the border between two plates of broken ground: 0 on it. */
export function border(x: number, y: number, seed: number, wrap: number): number {
  const ix = Math.floor(x);
  const iy = Math.floor(y);
  let first = 9;
  let second = 9;
  for (let dy = -1; dy <= 1; dy++) {
    for (let dx = -1; dx <= 1; dx++) {
      const cx = mod(ix + dx, wrap);
      const cy = mod(iy + dy, wrap);
      const away = Math.hypot(ix + dx + hash(cx, cy, seed) - x, iy + dy + hash(cx, cy, seed + 5) - y);
      if (away < first) [first, second] = [away, first];
      else if (away < second) second = away;
    }
  }
  return second - first;
}
