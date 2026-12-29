// The stock of pieces that skill scripts are put together from. Each draws one thing at one anchor, from
// how far through its time it is and nothing else: no piece remembers anything between frames.

import type { Draw } from './draw';
import { blend, clamp, easeIn, easeOut, noise, part, swell } from './math';

export interface Place {
  x: number;
  z: number;
}

/** The colours that are not a skill's own. They come from the file of scripts. */
export const TINTS = [
  'white', 'smoke', 'shadow', 'ember', 'gold', 'amber', 'up', 'down', 'black', 'char', 'rock', 'rockLight', 'wood',
  'soot', 'core', 'deep', 'magma', 'steel',
] as const;
export type Tints = Record<(typeof TINTS)[number], string>;

export interface Frame {
  /** Where this piece is put. */
  at: Place;
  /** Where the caster stands as it acts. */
  from: Place;
  /** What is aimed at, or the far end of what is covered. */
  to: Place;
  /** 0 to 1 through this piece's own time. */
  u: number;
  /** Milliseconds since it began, and how long it lasts. */
  ms: number;
  dur: number;
  color: string;
  /** The element, or null. */
  nature: string | null;
  /** Scales and counts from the script; 1 when not said. */
  size: number;
  count: number;
  /** Anything else the script says. */
  extra: Record<string, number>;
  /** Told apart from the other anchors and pieces of the same moment. */
  seed: number;
  unitId: number | null;
  casterId: number;
  tints: Tints;
}

export type Piece = (draw: Draw, f: Frame) => void;

const TAU = Math.PI * 2;

const heading = (from: Place, to: Place): [number, number] => {
  const dx = to.x - from.x;
  const dz = to.z - from.z;
  const long = Math.hypot(dx, dz) || 1;
  return [dx / long, dz / long];
};

const between = (a: Place, b: Place, k: number): Place => ({ x: a.x + (b.x - a.x) * k, z: a.z + (b.z - a.z) * k });

/** Where a shot is at k of the way, arched by `height`. */
function arc(f: Frame, k: number, height: number): { x: number; y: number; z: number } {
  const p = between(f.from, f.at, k);
  return { x: p.x, y: 1.1 + Math.sin(Math.PI * clamp(k)) * height, z: p.z };
}

/** Things that burn, and things that are more smoke than light. */
const burns = (f: Frame): boolean => f.nature === 'fire';
const MURKY = new Set(['poison', 'necrotic']);

/** How long the brightest of anything lasts; what is left after it is dark. */
const BRIGHT_MS = 420;

// Bright chips flying off, more of them small than large.
function sparks(draw: Draw, f: Frame, y: number, reach: number, count: number): void {
  for (let i = 0; i < count; i++) {
    const a = noise(f.seed + i) * TAU;
    const g = easeOut(f.u);
    const r = g * reach * (0.4 + noise(f.seed + i + 7));
    const size = (0.07 + 0.16 * noise(f.seed + i + 31) ** 2) * (1 - 0.7 * g) * f.size;
    draw.sprite(i % 3 ? 'glow' : 'spark', f.at.x + Math.cos(a) * r, y + Math.sin(a) * r * 0.7 - 0.5 * f.u * f.u, f.at.z,
      size * 1.5, i % 3 ? f.color : blend(f.color, f.tints.core, 0.6), 1 - f.u);
  }
}

// Billows: a dark underside and a paler top, each turning a little as it swells.
function puffs(draw: Draw, f: Frame, count: number, spread: number, rise: number, color: string,
  alpha: number): void {
  const g = easeOut(f.u);
  const dark = blend(color, f.tints.soot, 0.45);
  for (let i = 0; i < count; i++) {
    const a = noise(f.seed + i * 3) * TAU;
    const low = i % 2 === 0;
    draw.sprite('smoke', f.at.x + Math.cos(a) * g * spread, 0.2 + g * rise * (low ? 0.3 : 0.55 + 0.5 * noise(f.seed + i)),
      f.at.z + Math.sin(a) * g * spread * 0.8, (0.75 + 1.25 * g) * f.size, low ? dark : color,
      alpha * (1 - f.u) ** 1.3 * clamp(f.u * 8), a + (low ? 0.6 : -0.5) * f.u, false);
  }
}

/**
 * One lick of whatever the skill is made of, `k` of the way through its life: a tongue of fire that goes from
 * yellow to dark red to smoke, a coil of fumes, or a wisp of light whose edge melts into the dark.
 */
function lick(draw: Draw, f: Frame, x: number, y: number, z: number, size: number, k: number, alpha: number,
  turn = 0, sooty = 1): void {
  const fade = clamp(k * 7) * (1 - k);
  if (burns(f)) {
    const tall = size * (0.75 + 0.6 * k);
    if (k > 0.45) {
      draw.sprite('smoke', x, y + tall * 0.6, z + 0.03, tall * 1.2, f.tints.soot,
        0.6 * sooty * part(k, 0.45, 0.65) * (1 - k) * 2 * alpha, turn + k, false);
    }
    draw.sprite('flame', x, y, z, tall * 1.25, f.tints.deep, (0.2 + 0.6 * sooty) * fade * alpha, turn, false);
    draw.sprite('flame', x, y - tall * 0.06, z - 0.02, tall, f.color, 0.9 * fade * (1 - 0.6 * k) * alpha, turn * 0.8);
    draw.sprite('flame', x, y - tall * 0.16, z - 0.04, tall * 0.62, f.tints.core, 0.95 * (1 - part(k, 0.25, 0.7)) * fade * alpha, turn * 0.6);
    draw.sprite('glow', x, y - tall * 0.1, z - 0.05, tall * 0.7, f.color, 0.45 * (1 - part(k, 0.2, 0.6)) * fade * alpha);
  } else if (f.nature && MURKY.has(f.nature)) {
    draw.sprite('smoke', x, y, z, size * (1 + 0.6 * k), blend(f.color, f.tints.soot, 0.6), 0.85 * fade * alpha, turn + k, false);
    draw.sprite('smoke', x, y + size * 0.15, z - 0.02, size * (0.8 + 0.6 * k), blend(f.color, f.tints.soot, 0.3), 0.5 * fade * alpha, turn - k, false);
  } else {
    draw.sprite('smoke', x, y, z, size * (1 + 0.5 * k), blend(f.color, f.tints.soot, 0.45), 0.7 * fade * alpha, turn + k);
    draw.sprite('glow', x, y, z - 0.02, size * 0.5 * (1 - 0.6 * k), f.color, 0.75 * fade * alpha);
  }
}

export const PIECES: Record<string, Piece> = {
  // Wind-up: motes drawn in to the hands or to a point above.
  gather(draw, f) {
    const y = f.extra.y ?? 1.6;
    for (let i = 0; i < f.count * 12; i++) {
      const q = 1 - part(f.u, i * 0.03, 0.62 + i * 0.012);
      if (q <= 0) continue;
      const a = i * 2.4 + 1.6 * q;
      draw.sprite('glow', f.at.x + Math.cos(a) * q * 1.25 * f.size, y + Math.sin(i * 1.7) * q * 0.75,
        f.at.z + Math.sin(a) * q * 0.9 * f.size, (0.09 + 0.09 * noise(f.seed + i)) * f.size,
        i % 4 ? f.color : blend(f.color, f.tints.core, 0.6), clamp(f.u * 3) * (1 - 0.4 * q));
    }
    lick(draw, f, f.at.x, y, f.at.z - 0.15, 0.75 * f.u * f.size, 0.12 + 0.3 * ((f.ms / 260) % 1), 0.9 * f.u);
    draw.sprite('glow', f.at.x, y, f.at.z - 0.1, 0.5 * f.u * f.size, f.color, 0.7 * f.u);
    draw.shine(f.at.x, y, f.at.z - 0.4, f.color, 0.55 * f.u * f.size);
  },

  // An item waking on whoever wears it: a short hard star where it is worn.
  glint(draw, f) {
    const x = f.at.x + (f.extra.dx ?? 0);
    const y = f.extra.y ?? 1.2;
    const z = f.at.z + (f.extra.dz ?? 0) - 0.2;
    const up = part(f.u, 0, 0.22) * (1 - easeIn(part(f.u, 0.3, 1)));
    draw.sprite('glow', x, y, z, 1.15 * up * f.size, f.color, 0.75 * up);
    draw.sprite('spark', x, y, z - 0.03, 0.95 * up * f.size, blend(f.color, f.tints.core, 0.6), up, f.u * 1.2);
    draw.sprite('spark', x, y, z - 0.04, 0.5 * up * f.size, f.tints.white, up, -f.u * 1.6);
    for (let i = 0; i < 6; i++) {
      const a = noise(f.seed + i) * TAU;
      const r = easeOut(f.u) * 0.55 * f.size;
      draw.sprite('glow', x + Math.cos(a) * r, y + Math.sin(a) * r, z, 0.09 * f.size, f.color, 1 - f.u);
    }
    draw.shine(x, y, z - 0.3, f.color, 0.45 * up);
  },

  // The body itself: crouching, or rising up with the weapon held back.
  crouch(draw, f) {
    if (f.unitId !== null) draw.unit(f.unitId, { squash: 1 - 0.28 * easeOut(f.u) });
  },
  // Up fast, held there, and down fast at the end.
  raise(draw, f) {
    if (f.unitId === null) return;
    const up = easeOut(part(f.u, 0, 0.35)) * (1 - easeIn(part(f.u, 0.82, 1)));
    draw.unit(f.unitId, { dy: 0.6 * up * f.size, tilt: -0.35 * up });
    draw.sprite('glow', f.at.x, 2.1, f.at.z, 0.7 * up * f.size, f.color, 0.5 * up);
  },
  // A step forward and back with the blow.
  lunge(draw, f) {
    if (f.unitId === null) return;
    const [dx, dz] = heading(f.from, f.to);
    const k = 0.45 * swell(f.u) * f.size;
    draw.unit(f.unitId, { dx: dx * k, dz: dz * k, tilt: 0.25 * swell(f.u) });
  },
  // A target knocked back from where the blow came from.
  flinch(draw, f) {
    if (f.unitId === null) return;
    const [dx, dz] = heading(f.from, f.at);
    const away = Math.hypot(dx, dz) ? [dx, dz] : [0, 1];
    const k = 0.3 * swell(f.u) * f.size;
    draw.unit(f.unitId, {
      dx: away[0] * k, dz: away[1] * k, dy: (f.extra.hop ?? 0.2) * swell(f.u), tilt: -(f.extra.tilt ?? 0.3) * swell(f.u),
    });
  },
  vanish(draw, f) {
    draw.unit(f.casterId, { hidden: true });
  },
  // Already where it is going, though the walk there would still be on its way.
  arrive(draw, f) {
    draw.unit(f.casterId, { at: f.at });
  },

  // A curved cut across the target. `turn` is the angle of the cut.
  slash(draw, f) {
    const turn = f.extra.turn ?? 0.6;
    const size = 2.9 * f.size * (1 + 0.1 * f.u);
    draw.slash(f.at.x, 0.95, f.at.z - 0.25, turn, size, easeOut(part(f.u, 0, 0.55)) * 1.7, f.color, 1 - easeIn(f.u));
    draw.sprite('glow', f.at.x, 0.9, f.at.z - 0.3, 1.1 * f.size, f.color, 0.4 * (1 - part(f.u, 0.05, 0.4)));
    for (let i = 0; i < 9 * f.count; i++) {
      const a = turn + (noise(f.seed + i) - 0.5) * 1.6 + (i % 2) * Math.PI;
      const g = easeOut(part(f.u, 0.1, 1));
      if (g > 0) {
        draw.sprite('spark', f.at.x + Math.cos(a) * g * 1.6, 0.9 + Math.sin(a) * g * 1.1, f.at.z - 0.3,
          (0.15 * (1 - g) + 0.03) * f.size, i % 2 ? f.color : f.tints.steel, 1 - g);
      }
    }
  },
  // A heavy cut: a wide crescent with a hard bright edge along it, so that it reads at a glance.
  cross(draw, f) {
    const turn = f.extra.turn ?? 0.8;
    const grow = easeOut(part(f.u, 0, 0.3));
    const fade = 1 - easeIn(part(f.u, 0.35, 1));
    const reach = 1.35 * f.size * grow;
    const dx = Math.cos(turn) * reach;
    const dy = Math.sin(turn) * reach * 0.75;
    const z = f.at.z - 0.45;
    draw.beam(f.at.x - dx, 1 - dy, z, f.at.x + dx, 1 + dy, z, 0.75 * f.size * (1 - 0.6 * part(f.u, 0.3, 1)), f.color, fade);
    draw.beam(f.at.x - dx, 1 - dy, z - 0.02, f.at.x + dx, 1 + dy, z - 0.02, 0.15 * f.size, f.tints.steel, fade);
    draw.slash(f.at.x, 0.95, f.at.z - 0.3, turn + 1.57, 2.4 * f.size, grow * 1.7, f.color, fade * 0.8);
    draw.sprite('glow', f.at.x, 1, z, 1 * f.size, f.color, 0.45 * (1 - part(f.u, 0.05, 0.4)));
  },
  // A thrust: a short hard streak going through.
  stab(draw, f) {
    const [dx, dz] = heading(f.from, f.at);
    const reach = easeOut(part(f.u, 0, 0.4));
    const x = f.at.x - dx * (1.3 - 2 * reach);
    const z = f.at.z - dz * (1.3 - 2 * reach);
    draw.beam(x - dx * 1.3 * f.size, 1, z - dz * 1.3 * f.size, x, 1, z, 0.34 * f.size, f.color, 1 - f.u);
    draw.sprite('glow', x, 1, z, 0.6 * f.size, f.tints.steel, 0.6 * (1 - part(f.u, 0.2, 0.6)));
    sparks(draw, f, 1, 0.9, 6 * f.count);
  },

  // The ground splits from the caster to the far end, open by the time the piece is a third through.
  crack(draw, f) {
    const cool = 1 - 0.75 * part(f.ms, BRIGHT_MS, BRIGHT_MS + 500);
    draw.crack(f.from.x, f.from.z, f.to.x, f.to.z, easeOut(part(f.u, 0, 0.3)), f.tints.magma,
      cool * (1 - part(f.u, 0.6, 1)), f.ms / 1000);
    const open = between(f.from, f.to, 0.55);
    draw.shine(open.x, 0.5, open.z, f.tints.magma, 1.1 * easeOut(part(f.u, 0, 0.15)) * cool * (1 - part(f.u, 0.6, 1)));
  },
  // Lumps of rock thrown up and falling back.
  debris(draw, f) {
    const g = part(f.ms, 0, 750) * 0.75;
    if (f.ms >= 900) return;
    for (let i = 0; i < 12 * f.count; i++) {
      const a = noise(f.seed + i) * TAU;
      const v = 0.5 + noise(f.seed + i * 5) * 1.1;
      const y = (3.4 + 2.2 * noise(f.seed + i * 3)) * g - 8.6 * g * g;
      draw.rock(f.at.x + Math.cos(a) * v * g * 1.5, Math.max(0.06, y), f.at.z + Math.sin(a) * v * g * 1.5,
        (0.04 + 0.13 * noise(f.seed + i + 50) ** 2) * f.size * (1 - part(f.ms, 650, 900)), g * 9 * noise(i + f.seed));
    }
  },
  dust(draw, f) {
    puffs(draw, f, 8 * f.count, 1, 0.9, f.tints.smoke, 0.95);
  },
  smoke(draw, f) {
    puffs(draw, f, 14 * f.count, 1.1, 1.6, blend(f.color, f.tints.soot, 0.45), 0.8);
  },
  wave(draw, f) {
    const radius = (f.extra.from ?? 0.3) + 2.4 * f.size * easeOut(f.u);
    draw.ring(f.at.x, f.at.z, radius, f.color, 0.85 * (1 - f.u) ** 1.2, f.ms / 1000);
    // Dust driven along the ground ahead of it.
    for (let i = 0; i < 8; i++) {
      const a = (i / 8) * TAU + noise(f.seed + i);
      draw.sprite('smoke', f.at.x + Math.cos(a) * radius * 0.9, 0.14, f.at.z + Math.sin(a) * radius * 0.9,
        (0.5 + 0.5 * f.u) * Math.min(1.3, 0.5 + f.size * 0.5), f.tints.smoke, 0.3 * (1 - f.u), a, false);
    }
  },
  // Air or light pressed in (from 1 down to to) or thrown out.
  dome(draw, f) {
    const from = f.extra.from ?? 0.4;
    const to = f.extra.to ?? 2.4;
    const radius = (from + (to - from) * easeOut(f.u)) * f.size;
    const alpha = to < from ? f.u : 1 - f.u;
    draw.dome(f.at.x, 0.55, f.at.z, radius, f.color, 0.6 * alpha);
  },
  shards(draw, f) {
    const g = easeOut(f.u);
    for (let i = 0; i < 18 * f.count; i++) {
      const a = noise(f.seed + i) * TAU;
      const v = (1 + 1.6 * noise(f.seed + i + 7)) * f.size;
      draw.shard(f.at.x + Math.cos(a) * v * g, 0.7 + 1.6 * noise(f.seed + i + 2) * Math.sin(f.u * 2.6) - 0.3 * f.u,
        f.at.z + Math.sin(a) * v * g, 0.16, f.u * 9 * noise(f.seed + i + 1), f.color, 1 - f.u);
    }
  },

  // A bottle turning over as it is thrown, trailing drops.
  flask(draw, f) {
    const height = f.extra.height ?? 1.8;
    for (let i = 1; i < 7; i++) {
      const k = f.u - i * 0.05;
      if (k < 0) continue;
      const p = arc(f, k, height);
      draw.sprite('bubble', p.x, p.y, p.z, (0.34 - i * 0.03) * f.size, f.color, 0.9 - i * 0.12);
    }
    const p = arc(f, f.u, height);
    draw.sprite('glow', p.x, p.y, p.z, 1 * f.size, f.color, 0.35);
    draw.shine(p.x, p.y, p.z, f.color, 0.4);
    draw.sprite('flask', p.x, p.y, p.z, 0.75 * f.size, f.color, 1, -f.u * 7, false);
  },
  // A ball of the element with a tail, from the caster to the anchor over its time.
  bolt(draw, f) {
    const height = f.extra.height ?? 0.8;
    const way = Math.atan2(f.at.z - f.from.z, f.at.x - f.from.x) - Math.PI / 2;
    for (let i = 9; i >= 0; i--) {
      const k = f.u - i * 0.032;
      if (k < 0) continue;
      const p = arc(f, k, height);
      const sway = (noise(f.seed + i * 7) - 0.5) * 0.05 * i;
      // Tongues lie back along the way it came.
      lick(draw, f, p.x + sway, p.y + sway, p.z, (0.95 - i * 0.055) * f.size, 0.14 + i * 0.07, 1, way + Math.PI + sway * 4, 0.15);
    }
    const head = arc(f, f.u, height);
    draw.sprite('glow', head.x, head.y, head.z - 0.05, 0.62 * f.size, f.color, 0.9);
    draw.sprite('glow', head.x, head.y, head.z - 0.07, 0.34 * f.size, blend(f.color, f.tints.core, 0.7), 1);
    draw.shine(head.x, head.y, head.z, f.color, 1.1 * Math.min(1.3, f.size));
    for (let i = 0; i < 8 * f.count; i++) {
      const k = f.u - noise(f.seed + i) * 0.35;
      if (k < 0) continue;
      const p = arc(f, k, height);
      draw.sprite('glow', p.x + (noise(i + f.seed) - 0.5) * 0.6, p.y + (noise(i * 3) - 0.5) * 0.6, p.z,
        0.1 * f.size, f.color, 0.9 * (1 - (f.u - k) * 2.8));
    }
  },
  arrow(draw, f) {
    const height = f.extra.height ?? 0.6;
    const p = arc(f, f.u, height);
    const q = arc(f, Math.max(0, f.u - 0.06), height);
    draw.arrow(p.x, p.y, p.z, p.x - q.x || f.at.x - f.from.x, p.y - q.y, p.z - q.z || f.at.z - f.from.z,
      1 * f.size);
    draw.beam(q.x, q.y, q.z, p.x, p.y, p.z, 0.12 * f.size, f.color, 0.8);
  },
  // Arrows loosed up and out of sight.
  skyward(draw, f) {
    for (let i = 0; i < 5 * f.count; i++) {
      const k = part(f.u, i * 0.09, 0.55 + i * 0.09);
      if (k <= 0 || k >= 1) continue;
      const x = f.from.x + (i - 2) * 0.16;
      draw.arrow(x, 1.2 + k * 4.5, f.from.z + k * 0.8, 0, 1, 0.18, 0.9);
      draw.beam(x, 1.2 + k * 3.4, f.from.z + k * 0.6, x, 1.2 + k * 4.5, f.from.z + k * 0.8, 0.1, f.color, 1 - k);
    }
  },
  // Arrows coming down on a cell and sticking a while.
  rain(draw, f) {
    for (let i = 0; i < 4 * f.count; i++) {
      const start = noise(f.seed + i) * 0.35;
      const k = part(f.u, start, start + 0.16);
      if (k <= 0) continue;
      const x = f.at.x + (noise(f.seed + i * 3) - 0.5) * 1.1;
      const z = f.at.z + (noise(f.seed + i * 7) - 0.5) * 1;
      const y = 0.25 + (1 - k) * 4.5;
      if (f.u < 0.85) draw.arrow(x, y, z + (1 - k) * 0.6, 0, -1, -0.14, 1.05);
      if (k < 1) draw.beam(x, y + 1.3, z + (1 - k) * 0.7, x, y + 0.4, z + (1 - k) * 0.65, 0.09, f.color, 0.7);
      else draw.sprite('spark', x, 0.15, z, 0.45 * (1 - part(f.u, start + 0.16, start + 0.4)), f.color,
        1 - part(f.u, start + 0.16, start + 0.4));
    }
  },
  // A dark patch that warns of what is coming down.
  shade(draw, f) {
    const near = clamp(f.u * 2);
    const out = 1 - part(f.u, 0.75, 1);
    draw.stain(f.at.x, f.at.z, 0.9 * (0.5 + 0.5 * near), f.tints.black, 0.9 * near * out);
    // Its edge closes in as the arrows come down.
    draw.ring(f.at.x, f.at.z, 1.5 - 0.6 * near, f.color, 0.5 * near * out, f.ms / 1000);
  },
  // A thin line of light right through, from the caster to the far end and `past` it.
  pierce(draw, f) {
    const [dx, dz] = heading(f.from, f.to);
    const past = f.extra.past ?? 0.9;
    const head = between(f.from, { x: f.to.x + dx * past, z: f.to.z + dz * past }, easeOut(part(f.u, 0, 0.25)));
    const fade = 1 - part(f.u, 0.35, 1);
    draw.beam(f.from.x + dx * 0.5, 1, f.from.z + dz * 0.5, head.x, 1, head.z, 0.5 * fade * f.size, f.color, fade, true);
    draw.beam(f.from.x + dx * 0.5, 1, f.from.z + dz * 0.5, head.x, 1, head.z, 0.1 * f.size, f.tints.steel, fade, true);
    draw.sprite('glow', head.x, 1, head.z, 0.8 * f.size, f.color, 0.8 * fade);
    const lit = between(f.from, head, 0.6);
    draw.shine(lit.x, 1, lit.z, f.color, 0.9 * fade);
  },
  // Jagged lightning from the point before to this one. It changes shape a few times a second.
  lightning(draw, f) {
    const shown = f.u < 0.6 ? 1 : 1 - part(f.u, 0.6, 1);
    const step = Math.floor(f.ms / 60);
    const steps = 9;
    const pale = blend(f.color, f.tints.white, 0.75);
    let last = { x: f.from.x, y: 1.1, z: f.from.z };
    for (let i = 1; i <= steps; i++) {
      const k = i / steps;
      const p = between(f.from, f.at, k);
      const jag = i === steps ? 0 : 0.6;
      const next = {
        x: p.x + (noise(f.seed + step * 13 + i) - 0.5) * jag, y: 1.1 + (noise(f.seed + step * 7 + i * 3) - 0.5) * jag,
        z: p.z + (noise(f.seed + step * 5 + i * 11) - 0.5) * jag,
      };
      draw.beam(last.x, last.y, last.z, next.x, next.y, next.z, 0.62 * f.size, f.color, 0.6 * shown);
      draw.beam(last.x, last.y, last.z, next.x, next.y, next.z, 0.13 * f.size, pale, shown);
      // Every other joint throws off a branch that forks once and dies out.
      if (i % 2 === 1 && i < steps) {
        const a = noise(f.seed + step * 3 + i) * TAU;
        const long = 0.45 + 0.6 * noise(f.seed + step + i * 5);
        const mid = { x: next.x + Math.cos(a) * long * 0.6, y: next.y + (noise(i + step) - 0.6) * 0.7, z: next.z + Math.sin(a) * long * 0.6 };
        draw.beam(next.x, next.y, next.z, mid.x, mid.y, mid.z, 0.16 * f.size, f.color, 0.95 * shown);
        draw.beam(next.x, next.y, next.z, mid.x, mid.y, mid.z, 0.05 * f.size, pale, 0.9 * shown);
        for (const bend of [-0.6, 0.7]) {
          draw.beam(mid.x, mid.y, mid.z, mid.x + Math.cos(a + bend) * long * 0.5, Math.max(0.1, mid.y - 0.25),
            mid.z + Math.sin(a + bend) * long * 0.5, 0.09 * f.size, f.color, 0.7 * shown);
        }
      }
      last = next;
    }
    draw.sprite('glow', f.at.x, 1.1, f.at.z - 0.2, 1.1 * f.size, f.color, 0.7 * shown);
    // It lights the ground it passes over and the one it strikes, dying away rather than going out.
    const half = between(f.from, f.at, 0.5);
    draw.shine(f.at.x, 1.4, f.at.z - 0.5, f.color, 2 * f.size * (1 - f.u) ** 1.5);
    draw.shine(half.x, 1.2, half.z, f.color, 1.3 * f.size * (1 - f.u) ** 1.5);
    sparks(draw, f, 1.1, 1.1, 10);
  },
  flames(draw, f) {
    // High for a moment, then low and broken, with smoke over it.
    const high = 1 - 0.55 * part(f.ms, BRIGHT_MS * 0.6, BRIGHT_MS + 200);
    const out = clamp(f.u * 6) * (1 - part(f.u, 0.55, 1));
    for (let i = 0; i < 7 * f.count; i++) {
      const phase = (f.ms / (420 + 160 * noise(f.seed + i * 9)) + noise(f.seed + i)) % 1;
      const x = f.at.x + (noise(f.seed + i * 3) - 0.5) * 1.25;
      const z = f.at.z + (noise(f.seed + i * 5) - 0.5) * 1;
      const size = (0.6 + 0.5 * noise(f.seed + i * 7)) * high * f.size;
      lick(draw, f, x, size * 0.42 + phase * 0.5 * high, z, size, phase, out * (0.5 + 0.5 * high), (noise(f.seed + i) - 0.5) * 0.5);
    }
    for (let i = 0; i < 5 * f.count; i++) {
      const phase = (f.ms / 900 + noise(f.seed + i * 13)) % 1;
      draw.sprite('glow', f.at.x + (noise(f.seed + i * 17) - 0.5) * 1.3 + Math.sin(phase * 6 + i) * 0.12, 0.2 + phase * 1.8,
        f.at.z + (noise(f.seed + i * 19) - 0.5), 0.07, blend(f.color, f.tints.core, 0.4), out * (1 - phase));
    }
    draw.shine(f.at.x, 0.7, f.at.z, f.color, 0.9 * out * high * f.size);
  },
  // A burst of light at one point.
  blast(draw, f) {
    const g = easeOut(f.u);
    const n = Math.round(13 * f.count);
    // What it is made of thrown outwards, the nearer ones in front, going dark from the edge in.
    for (let i = 0; i < n; i++) {
      const a = (i / n) * TAU + noise(f.seed + i) * 0.8;
      const r = g * (0.45 + 0.9 * noise(f.seed + i * 3)) * f.size;
      const up = Math.sin(a) * r;
      lick(draw, f, f.at.x + Math.cos(a) * r * 1.15, Math.max(0.35, 0.85 + up * 0.85), f.at.z - 0.1 + 0.25 * Math.sin(a),
        (0.9 + 0.9 * g) * (0.7 + 0.5 * noise(f.seed + i * 5)) * f.size, 0.14 + 0.78 * f.u * (0.7 + 0.45 * noise(f.seed + i * 7)),
        1, a - Math.PI / 2);
    }
    draw.sprite('glow', f.at.x, 0.8, f.at.z, (1.2 + 2 * g) * f.size, f.color, 0.5 * (1 - f.u) ** 2);
    draw.sprite('glow', f.at.x, 0.8, f.at.z - 0.2, 1.1 * f.size, blend(f.color, f.tints.core, 0.7), 0.85 * (1 - part(f.ms, 40, 170)));
    draw.shine(f.at.x, 1.2, f.at.z, f.color, 1.8 * (1 - f.u) ** 1.4 * f.size);
    sparks(draw, f, 0.8, 2, 16 * f.count);
  },
  scorch(draw, f) {
    const left = 1 - part(f.u, 0.6, 1);
    draw.stain(f.at.x, f.at.z, 0.9 * f.size, f.tints.char, 0.8 * left);
    // The last of the heat in it.
    draw.stain(f.at.x, f.at.z, 0.42 * f.size, f.tints.deep, 0.4 * left * (1 - part(f.ms, BRIGHT_MS, 1300)));
  },
  // A column from the sky onto the cell.
  pillar(draw, f) {
    const drop = easeOut(part(f.u, 0, 0.18));
    const fade = 1 - part(f.u, 0.35, 0.95);
    draw.pillar(f.at.x, f.at.z, 0.72 * f.size * (1 + 0.2 * f.u), 6.5 * drop, f.color, 0.85 * fade, f.ms / 1000);
    // Fire runs up it, and spreads where it stands.
    for (let i = 0; i < 12; i++) {
      const phase = (f.ms / 480 + noise(f.seed + i)) % 1;
      const a = noise(f.seed + i * 3) * TAU + phase;
      const r = 0.72 * f.size * (1 + 0.4 * (1 - phase));
      lick(draw, f, f.at.x + Math.cos(a) * r, 0.35 + phase * 2.6 * drop, f.at.z + Math.sin(a) * r * 0.8, 0.85 * f.size ** 0.5, phase,
        fade * drop, -Math.cos(a) * 0.3);
    }
    draw.sprite('glow', f.at.x, 0.3, f.at.z, 2.2 * f.size, f.color, 0.45 * (1 - part(f.u, 0.1, 0.5)));
    draw.shine(f.at.x, 1.6, f.at.z - 0.6, f.color, 2 * drop * fade * Math.min(1.2, f.size));
  },
  // Mist that rolls slowly over a cell, with bubbles coming up.
  cloud(draw, f) {
    const born = clamp(f.ms / 700);
    const fade = born * (1 - part(f.ms, f.dur - 500, f.dur));
    if (f.nature && !MURKY.has(f.nature)) {
      // Not fumes but the thing itself lying there: low fire, or motes of light over ground that glows faintly.
      const dark = blend(f.color, f.tints.soot, 0.75);
      draw.stain(f.at.x, f.at.z, 1.05 * born * f.size, burns(f) ? f.tints.char : dark, 0.65 * fade);
      for (let i = 0; i < 5 * f.count; i++) {
        const phase = (f.ms / (burns(f) ? 520 : 1700) + noise(f.seed + i * 5)) % 1;
        const x = f.at.x + (noise(f.seed + i * 3) - 0.5) * 1.35;
        const z = f.at.z + (noise(f.seed + i * 7) - 0.5) * 1.1;
        if (burns(f)) lick(draw, f, x, 0.25 + phase * 0.35, z, 0.55 * f.size, phase, 0.85 * fade, 0, 0.6);
        else {
          draw.sprite('smoke', x, 0.2 + phase * 0.3, z, (0.9 + 0.3 * phase) * f.size, dark, 0.4 * fade * swell(phase), phase, false);
          draw.sprite('glow', x, 0.12 + phase * 0.9, z, 0.13 * f.size, f.color, 0.9 * fade * swell(phase));
        }
      }
      draw.shine(f.at.x, 0.6, f.at.z, f.color, 0.45 * fade);
      return;
    }
    const soot = blend(f.color, f.tints.soot, 0.72);
    const murk = blend(f.color, f.tints.soot, 0.45);
    const pale = blend(f.color, f.tints.smoke, 0.4);
    // Dark on the ground, then fumes in three layers, each paler, thinner and slower to turn than the one below.
    draw.stain(f.at.x, f.at.z, 1.1 * born * f.size, soot, 0.7 * fade);
    for (let i = 0; i < 9 * f.count; i++) {
      const layer = i % 3;
      const a = (i / 9) * TAU + noise(f.seed + i) + (f.ms / (2200 + layer * 900)) * (layer === 1 ? -1 : 1);
      const r = (0.3 + 0.55 * noise(f.seed + i + 2)) * born;
      const swellBy = 1 + 0.12 * Math.sin(f.ms / 600 + i * 1.7);
      draw.sprite('smoke', f.at.x + Math.cos(a) * r, 0.16 + 0.17 * layer + 0.08 * noise(f.seed + i + 3), f.at.z + Math.sin(a) * r * 0.85,
        (1.35 - 0.2 * layer + 0.4 * noise(f.seed + i + 4)) * f.size * swellBy, layer === 0 ? soot : layer === 1 ? murk : pale,
        (layer === 0 ? 0.75 : layer === 1 ? 0.55 : 0.32) * fade, a * 0.5, false);
    }
    for (let i = 0; i < 2; i++) {
      const phase = (f.ms / 1100 + noise(f.seed + i * 9)) % 1;
      draw.sprite('bubble', f.at.x + (noise(f.seed + i * 4) - 0.5), 0.15 + phase * 0.7,
        f.at.z + (noise(f.seed + i * 6) - 0.5), 0.08 + 0.1 * phase, f.color, 0.7 * fade * (1 - phase));
    }
  },
  // Smoke and motes where someone vanishes or comes back.
  shadow(draw, f) {
    // The ground around goes dark before the smoke has gone.
    draw.stain(f.at.x, f.at.z, 1.5 * f.size * easeOut(f.u), f.tints.black, 0.75 * swell(f.u));
    puffs(draw, f, 16 * f.count, 1.1, 1, f.tints.shadow, 0.95);
    for (let i = 0; i < 9; i++) {
      const a = i * 0.8;
      draw.sprite('glow', f.at.x + Math.cos(a) * f.u * 1.2, 0.4 + f.u * 1.7 * noise(f.seed + i),
        f.at.z + Math.sin(a) * f.u, 0.13, f.color, 1 - f.u);
    }
    draw.shine(f.at.x, 0.8, f.at.z, f.color, 0.5 * (1 - f.u));
  },
  // Shapes left along the way, bowed out to one side.
  ghosts(draw, f) {
    const [dx, dz] = heading(f.from, f.at);
    for (let i = 0; i < 4; i++) {
      const q = part(f.u, i * 0.1, 0.55 + i * 0.1);
      if (q <= 0 || q >= 1) continue;
      const k = (i + 0.5) / 4;
      const bow = Math.sin(k * Math.PI) * 0.9;
      const p = between(f.from, f.at, k);
      const [x, y, z] = [p.x - dz * bow, 0.5 * Math.sin(k * Math.PI), p.z + dx * bow];
      draw.ghost(x, y, z, blend(f.color, f.tints.soot, 0.5), 0.4 * (1 - q));
      // It comes apart into smoke as it is left behind.
      for (let n = 0; n < 4; n++) {
        draw.sprite('smoke', x + (noise(f.seed + i * 5 + n) - 0.5) * 0.4 * (1 + q), y + 0.25 + n * 0.32 + 0.3 * q, z - 0.1,
          (0.7 + 0.5 * q) * (1.1 - n * 0.12), blend(f.color, f.tints.shadow, 0.6), 0.75 * (1 - q), n + q, false);
      }
    }
    draw.beam(f.from.x, 0.7, f.from.z, f.at.x, 0.7, f.at.z, 0.4 * (1 - f.u), f.color, 0.22 * (1 - f.u));
  },
  // Notes flying from the caster to the anchor.
  notes(draw, f) {
    for (let i = 0; i < 6 * f.count; i++) {
      const q = part(f.u, i * 0.06 / f.count, 0.6 + i * 0.06 / f.count);
      if (q <= 0 || q >= 1) continue;
      const g = q * q * (3 - 2 * q);
      const p = between(f.from, f.at, g);
      const y = 1.3 - 0.2 * g + Math.sin(g * Math.PI) * 1.2 + 0.25 * Math.sin(i * 2 + f.ms / 90);
      const side = Math.sin(i * 1.9 + f.seed) * 0.5 * (1 - g);
      draw.sprite('note', p.x, y, p.z + side, 0.5 * f.size, i % 2 ? f.tints.gold : f.color, Math.sin(q * Math.PI) * 1.3,
        Math.sin(f.ms / 120 + i) * 0.35, false);
      draw.sprite('glow', p.x, y, p.z + side, 0.7 * f.size, i % 2 ? f.tints.amber : f.color, 0.3 * Math.sin(q * Math.PI));
    }
  },
  // Notes going round someone, drawing closer.
  orbit(draw, f) {
    for (let i = 0; i < 5 * f.count; i++) {
      const a = (i / 5) * TAU + f.ms / 170;
      const r = 1.1 - 0.75 * easeIn(f.u);
      draw.sprite('note', f.at.x + Math.cos(a) * r, 0.7 + i * 0.12 + 0.3 * f.u, f.at.z + Math.sin(a) * r * 0.7,
        0.42 * f.size, i % 2 ? f.tints.gold : f.color, clamp(f.u * 4) * (1 - part(f.u, 0.85, 1)), 0, false);
    }
  },
  // Motes of light floating up.
  // With `solid` the motes cover what is behind them, so that their colour holds on bright wood.
  rise(draw, f) {
    const add = !f.extra.solid;
    const pale = blend(f.color, f.tints.core, 0.5);
    for (let i = 0; i < 12 * f.count; i++) {
      const k = part(f.u * 1.5 - (i / (12 * f.count)) * 0.5, 0, 1);
      if (k <= 0 || k >= 1) continue;
      const a = i * 2.4 + f.seed + k * 1.2;
      const size = (0.1 + 0.12 * noise(f.seed + i * 3)) * (add ? 1 : 1.5) * f.size;
      draw.sprite(i % 4 ? 'glow' : 'spark', f.at.x + Math.cos(a) * (0.6 - 0.15 * k), 0.12 + k * 1.9 * f.size,
        f.at.z + Math.sin(a) * 0.45, size, i % 4 ? f.color : pale, swell(k), 0, add || i % 4 === 0);
    }
    draw.sprite('smoke', f.at.x, 0.55, f.at.z + 0.1, 1.7 * f.size ** 0.5, blend(f.color, f.tints.soot, 0.35), 0.5 * swell(f.u), f.u);
    draw.shine(f.at.x, 0.9, f.at.z - 0.3, f.color, 0.75 * swell(f.u));
  },
  rune(draw, f) {
    draw.rune(f.at.x, f.at.z, (0.7 + 0.35 * easeOut(f.u)) * f.size, f.ms / 500, f.color,
      0.8 * clamp(f.u * 4) * (1 - part(f.u, 0.55, 1)));
    draw.shine(f.at.x, 0.5, f.at.z, f.color, 0.4 * clamp(f.u * 4) * (1 - part(f.u, 0.55, 1)));
  },
  // Tongues of fire at the feet of someone heartened.
  fervor(draw, f) {
    const out = clamp(f.u * 6) * (1 - part(f.u, 0.55, 1));
    const flame = { ...f, nature: 'fire' };
    for (let i = 0; i < 9; i++) {
      const a = (i / 9) * TAU;
      const phase = (f.ms / 430 + noise(f.seed + i)) % 1;
      lick(draw, flame, f.at.x + Math.cos(a) * 0.62, 0.2 + phase * 0.3, f.at.z + Math.sin(a) * 0.5,
        (0.42 + 0.15 * noise(f.seed + i * 3)) * f.size, phase, 0.85 * out);
    }
    draw.shine(f.at.x, 0.5, f.at.z, f.color, 0.7 * out);
  },
  // A clear shell that closes round someone.
  shell(draw, f) {
    const grow = easeOut(part(f.u, 0, 0.25));
    draw.dome(f.at.x, 0.8, f.at.z, (1.5 - 0.55 * grow) * f.size, f.color,
      (f.extra.glow ?? 0.8) * clamp(f.u * 6) * (1 - part(f.u, 0.6, 1)));
    draw.ring(f.at.x, f.at.z, 0.95 * f.size, f.color, 0.45 * (1 - f.u), f.ms / 1000);
    draw.shine(f.at.x, 1, f.at.z - 0.5, f.color, 0.5 * clamp(f.u * 6) * (1 - part(f.u, 0.4, 1)));
  },
  sparkle(draw, f) {
    sparks(draw, f, f.extra.y ?? 0.95, 1, 10 * f.count);
    draw.sprite('glow', f.at.x, f.extra.y ?? 0.95, f.at.z - 0.2, 0.95 * f.size, f.color, 0.55 * (1 - part(f.u, 0, 0.45)));
  },
  // One arrow up or down over whoever was strengthened or weakened.
  up(draw, f) {
    draw.sprite('up', f.at.x + 0.45, 1.9 + 0.5 * easeOut(f.u), f.at.z, 0.55, f.tints.up, 1 - part(f.u, 0.7, 1), 0, false);
  },
  down(draw, f) {
    draw.sprite('down', f.at.x + 0.45, 2.4 - 0.5 * easeOut(f.u), f.at.z, 0.55, f.tints.down, 1 - part(f.u, 0.7, 1), 0, false);
  },
  flash(draw, f) {
    draw.light(f.at.x, 1.3, f.at.z, f.color, 1.3 * f.size * (1 - f.u));
  },
  shake(draw, f) {
    draw.shake(0.12 * f.size * (1 - f.u));
  },
};

/** The pieces that cut or thrust: not for what helps. */
export const BLADES = ['slash', 'stab', 'cross'];
