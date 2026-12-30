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
  /** The middle of all the cells it covers. */
  mid: Place;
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
  /** Which of how many it is, where a step is drawn more than once. */
  nth: number;
  of: number;
  tints: Tints;
  /** For what stays: milliseconds since it was over, below 0 until then. */
  left: number;
  /** For what is on someone: how much of it. */
  stacks: number;
  /** For what stays: whom it hurt, and when. */
  hits: readonly { t: number; targetId: number }[];
  t: number;
  whereIs(unitId: number, t: number): Place;
}

export type Piece = (draw: Draw, f: Frame) => void;

const TAU = Math.PI * 2;
const smooth = (k: number): number => k * k * (3 - 2 * k);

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
  const [dx, dz] = heading(f.from, f.at);
  // Its own way round, and from the tip of what sends it.
  const side = Math.sin(Math.PI * clamp(k)) * ((f.extra.bend ?? 0) + (f.nth - (f.of - 1) / 2) * (f.extra.fan ?? 0));
  const near = 1 - clamp(k);
  return {
    x: p.x - dz * side + (f.extra.sx ?? 0) * near,
    y: 1.1 + ((f.extra.sy ?? 1.1) - 1.1) * near + Math.sin(Math.PI * clamp(k)) * height,
    z: p.z + dx * side + (f.extra.sz ?? 0) * near,
  };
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

/** Which way it goes: from where it came to where it is, or on to the end when it starts right there. */
function toward(f: Frame): [number, number] {
  const near = heading(f.from, f.at);
  if (near[0] || near[1]) return near;
  const on = heading(f.from, f.to);
  return on[0] || on[1] ? on : [0, 1];
}

/** Which way a fan opens: to the middle of its cells. */
function across(f: Frame): [number, number] {
  const mid = heading(f.from, f.mid);
  return mid[0] || mid[1] ? mid : heading(f.from, f.to);
}

type Point = [x: number, y: number, z: number];

// One length of a line made of several. A streak fades at its ends, so each reaches into the next by as much.
function strand(draw: Draw, a: Point, b: Point, width: number, color: string, alpha: number, over = false): void {
  const by = (i: number): number => (b[i] - a[i]) * 0.0435;
  draw.beam(a[0] - by(0), a[1] - by(1), a[2] - by(2), b[0] + by(0), b[1] + by(1), b[2] + by(2), width, color, alpha, over);
}

// The way a blade went, as far as it has come: thin where it began, wide at the edge, with a hard bright rim.
function trail(draw: Draw, f: Frame, path: (k: number) => Point, reach: number, width: number, alpha: number, long = 1): void {
  const n = 16;
  let last = path(Math.max(0, reach - long));
  for (let i = 1; i <= n; i++) {
    const k = Math.max(0, reach - long) + (reach - Math.max(0, reach - long)) * (i / n);
    const next = path(k);
    const thick = i / n;
    strand(draw, last, next, width * (0.2 + 0.8 * thick), f.color, alpha * thick * 0.8, true);
    strand(draw, last, next, width * 0.22 * thick, f.tints.steel, alpha * thick, true);
    last = next;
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
    const [here, next] = [arc(f, f.u, height), arc(f, f.u + 0.03, height)];
    const way = Math.atan2(next.z - here.z, next.x - here.x) - Math.PI / 2;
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
  // The weapon swung flat round the front, through every cell of it.
  sweep(draw, f) {
    const [dx, dz] = across(f);
    const mid = Math.atan2(dz, dx);
    const half = f.extra.half ?? 1.35;
    const r = 1.65 * f.size;
    const fade = 1 - easeIn(part(f.u, 0.45, 1));
    const reach = easeOut(part(f.u, 0, 0.5));
    const at = (k: number): Point => {
      const a = mid + half - 2 * half * k;
      return [f.from.x + Math.cos(a) * r, 1.05 - 0.35 * k, f.from.z + Math.sin(a) * r];
    };
    trail(draw, f, at, reach, 1.45 * f.size, fade);
    trail(draw, { ...f, color: f.tints.steel }, (k) => {
      const [x, y, z] = at(k);
      return [f.from.x + (x - f.from.x) * 0.72, y - 0.12, f.from.z + (z - f.from.z) * 0.72];
    }, reach, 0.3 * f.size, fade * 0.6);
    const [hx, hy, hz] = at(reach);
    draw.sprite('glow', hx, hy, hz - 0.1, 0.8 * f.size, f.color, 0.7 * fade * (1 - part(f.u, 0.4, 0.7)));
    draw.shine(hx, hy, hz, f.color, 0.8 * fade);
    for (let i = 0; i < 14; i++) {
      const born = 0.5 * noise(f.seed + i);
      const v = part(f.u, born, born + 0.45);
      if (v <= 0 || v >= 1) continue;
      const [x, y, z] = at(easeOut(born * 2));
      const out = 1 + 0.45 * v;
      draw.sprite('spark', f.from.x + (x - f.from.x) * out, y + 0.35 * v - 0.7 * v * v, f.from.z + (z - f.from.z) * out, 0.16 * (1 - v), f.tints.steel, 1 - v);
    }
  },
  // One blow from high over the head straight down on the target.
  hew(draw, f) {
    const [dx, dz] = toward(f);
    const r = 2.5 * f.size;
    const at = (k: number): Point => {
      const a = 1.95 - 2.05 * k;
      return [f.at.x + dx * (Math.cos(a) * r - 0.95 * r), 0.35 + Math.max(0, Math.sin(a)) * r, f.at.z + dz * (Math.cos(a) * r - 0.95 * r) - 0.3];
    };
    trail(draw, f, at, easeIn(part(f.u, 0, 0.3)), 1.7 * f.size, 1 - easeIn(part(f.u, 0.45, 1)));
  },
  // The metal itself breaking up where a heavy blow lands: long hard rays, and chips.
  burst(draw, f) {
    const g = easeOut(part(f.u, 0, 0.45));
    const out = 1 - easeIn(part(f.u, 0.2, 1));
    const y = f.extra.y ?? 0.8;
    for (let i = 0; i < 11; i++) {
      const a = (i / 11) * TAU + noise(f.seed + i) * 0.4;
      const r = (0.8 + 1.1 * noise(f.seed + i * 3)) * f.size;
      const [near, far] = [r * g * 0.55 * (0.4 + f.u), r * g];
      draw.beam(f.at.x + Math.cos(a) * near, y + Math.sin(a) * near * 0.8, f.at.z - 0.4, f.at.x + Math.cos(a) * far, Math.max(0.05, y + Math.sin(a) * far * 0.8),
        f.at.z - 0.4, 0.17 * out * f.size, i % 2 ? f.color : f.tints.core, out, true);
    }
    draw.sprite('spark', f.at.x, y, f.at.z - 0.45, 1.35 * f.size * (1 - part(f.u, 0.1, 0.5)), f.tints.white, 1 - part(f.u, 0.05, 0.45), 0.4);
    draw.shine(f.at.x, 1, f.at.z - 0.5, f.color, 1.3 * out);
    sparks(draw, f, y, 1.7, 14 * f.count);
  },
  // The ground broken under someone: lines running out from one point.
  split(draw, f) {
    const open = easeOut(part(f.u, 0, 0.18));
    const left = 1 - part(f.u, 0.55, 1);
    draw.stain(f.at.x, f.at.z, 1.1 * f.size * open, f.tints.char, 0.7 * left);
    for (let i = 0; i < 7; i++) {
      let a = (i / 7) * TAU + noise(f.seed + i) * 0.7;
      let [x, z] = [f.at.x, f.at.z];
      for (let n = 0; n < 3; n++) {
        const long = (0.5 + 0.34 * noise(f.seed + i * 5 + n)) * f.size * open;
        const [nx, nz] = [x + Math.cos(a) * long, z + Math.sin(a) * long];
        for (let s = 0; s < 4; s++) draw.stain(x + (nx - x) * (s / 4), z + (nz - z) * (s / 4), 0.15 * (1 - n * 0.24) * f.size, f.tints.black, left);
        draw.beam(x, 0.05, z, nx, 0.05, nz, 0.17 * f.size * (1 - n * 0.25), f.tints.magma, 0.95 * left * (1 - 0.7 * part(f.ms, 250, 900)));
        [x, z] = [nx, nz];
        a += (noise(f.seed + i * 7 + n) - 0.5) * 1.3;
      }
    }
  },
  // A flat shove: a disc of pressed air standing upright between the two, and lines of force through it.
  bash(draw, f) {
    const [dx, dz] = toward(f);
    const g = easeOut(part(f.u, 0, 0.6));
    const out = 1 - easeIn(part(f.u, 0.25, 1));
    const c = { x: f.at.x - dx * (0.6 - 0.75 * g), z: f.at.z - dz * (0.6 - 0.75 * g) };
    const plate = (r: number, width: number, color: string, alpha: number, back: number): void => {
      for (let i = 0; i < 18; i++) {
        const [a, b] = [(i / 18) * TAU, ((i + 1) / 18) * TAU];
        const at = (w: number): Point => [c.x - dx * back - dz * Math.cos(w) * r, 1 + Math.sin(w) * r, c.z - dz * back + dx * Math.cos(w) * r - 0.1];
        strand(draw, at(a), at(b), width, color, alpha, true);
      }
    };
    plate((0.35 + 0.75 * g) * f.size, 0.3 * f.size, f.color, out, 0);
    plate((0.3 + 0.7 * g) * f.size, 0.08 * f.size, f.tints.steel, out, 0);
    plate((0.2 + 0.4 * g) * f.size, 0.14 * f.size, f.color, 0.6 * out, 0.35);
    for (let i = 0; i < 6; i++) {
      const a = (i / 6) * TAU + 0.4;
      const [side, up] = [Math.cos(a) * 0.5 * f.size, 1 + Math.sin(a) * 0.5 * f.size];
      const k = 0.2 + 1.2 * g;
      draw.beam(c.x - dz * side + dx * k * 0.5, up, c.z + dx * side + dz * k * 0.5, c.x - dz * side + dx * k, up, c.z + dx * side + dz * k, 0.09 * f.size, f.tints.steel, out);
    }
    draw.sprite('glow', c.x, 1, c.z - 0.25, 1.1 * f.size, f.tints.steel, 0.6 * (1 - part(f.u, 0, 0.35)));
  },
  // Two rows of teeth that snap shut on the target.
  bite(draw, f) {
    const shut = easeIn(part(f.u, 0, 0.3));
    const fade = 1 - part(f.u, 0.5, 1);
    const z = f.at.z - 0.4;
    const gap = 0.75 * (1 - shut) * f.size;
    for (const row of [1, -1]) {
      for (let i = 0; i < 5; i++) {
        const x = f.at.x + (i - 2) * 0.2 * f.size;
        const root = 1 + row * (gap + 0.34 * f.size - Math.abs(i - 2) * 0.05);
        draw.beam(x, root, z, x, root - row * 0.32 * f.size, z, 0.14 * f.size, f.color, fade);
        draw.beam(x, root, z - 0.02, x, root - row * 0.24 * f.size, z - 0.02, 0.05 * f.size, f.tints.core, fade);
      }
    }
    if (shut >= 1) sparks(draw, f, 1, 1.1, 10 * f.count);
  },
  // Three furrows side by side, raked all the way round the one who does it.
  claws(draw, f) {
    const reach = easeOut(part(f.u, 0, 0.45));
    const fade = 1 - easeIn(part(f.u, 0.4, 1));
    const n = 18;
    for (let claw = 0; claw < 3; claw++) {
      const wide = (0.85 + 0.28 * claw) * f.size;
      const at = (k: number): Point => [f.at.x + Math.cos(k * TAU) * wide, 0.55 + 0.22 * claw, f.at.z + Math.sin(k * TAU) * wide * 0.75];
      for (let i = 0; i < n * reach; i++) {
        const thick = 0.35 + 0.65 * (i / (n * reach));
        strand(draw, at(i / n), at((i + 1) / n), 0.17 * thick, f.color, fade, true);
        strand(draw, at(i / n), at((i + 1) / n), 0.05 * thick, f.tints.core, fade, true);
      }
    }
    draw.stain(f.at.x, f.at.z, 1.3 * f.size * reach, f.tints.black, 0.3 * fade);
    draw.shine(f.at.x, 0.6, f.at.z, f.color, 0.5 * swell(f.u));
  },
  // The way of a leap drawn behind the one who leaps.
  pounce(draw, f) {
    const k = easeOut(part(f.u, 0, 0.45));
    const fade = 1 - part(f.u, 0.45, 1);
    const at = (w: number): Point => {
      const p = between(f.from, f.at, w);
      return [p.x, 0.5 + Math.sin(Math.PI * w) * 1.6, p.z - 0.15];
    };
    for (let i = 0; i < 16; i++) {
      const a = (i / 16) * k;
      strand(draw, at(a), at(a + k / 16), 0.32 * (i / 16) * f.size, f.color, fade * (i / 16), true);
    }
    const [x, y, z] = at(k);
    draw.sprite('glow', x, y, z, 0.7 * f.size, f.color, 0.7 * fade);
  },
  // A plate over the chest split in two, its pieces falling: the armour there is open while it stays.
  torn(draw, f) {
    const on = clamp(f.ms / 200) * (1 - part(f.left, 0, 300));
    const beat = 0.75 + 0.25 * Math.sin(f.ms / 260);
    const z = f.at.z - 0.55;
    const half = (side: number): void => {
      const x = f.at.x + side * 0.2;
      const line = (ax: number, ay: number, bx: number, by: number): void => {
        draw.beam(x + side * ax, ay, z, x + side * bx, by, z, 0.13, f.color, on * beat);
        draw.beam(x + side * ax, ay, z - 0.02, x + side * bx, by, z - 0.02, 0.04, f.tints.core, on * beat);
      };
      line(0.02, 1.3, 0.36, 1.2);
      line(0.36, 1.2, 0.28, 0.72);
      line(0.28, 0.72, -0.08, 0.5);
      line(0.02, 1.3, -0.1, 1);
      line(-0.1, 1, 0.06, 0.82);
      line(0.06, 0.82, -0.08, 0.5);
    };
    half(-1);
    half(1);
    for (let i = 0; i < 4; i++) {
      const k = (f.ms / 900 + noise(f.seed + i)) % 1;
      draw.shard(f.at.x + (noise(f.seed + i * 5) - 0.5) * 0.9, 1.05 - k, z - 0.05, 0.11, k * 6, f.tints.steel, on * (1 - k));
    }
    draw.ring(f.at.x, f.at.z, 0.72, f.color, 0.5 * on * beat, f.ms / 700);
  },
  // One fang for each layer a blow has grown on this one, in a row before the feet.
  tally(draw, f) {
    const on = clamp(f.ms / 150) * (1 - part(f.left, 0, 200));
    const z = f.at.z - 0.6;
    const beat = 0.85 + 0.15 * Math.sin(f.ms / 240);
    for (let i = 0; i < f.stacks; i++) {
      // Beside the body and at its brow, where no one standing before it hides them.
      const x = f.at.x - 0.85 - (i % 2) * 0.55;
      const y = 1.95 - Math.floor(i / 2) * 0.66;
      draw.sprite('glow', x, y - 0.25, z, 1.1, f.color, 0.75 * on * beat);
      draw.beam(x, y, z - 0.02, x, y - 0.55, z - 0.02, 0.46, f.color, on, true);
      draw.beam(x, y - 0.03, z - 0.04, x, y - 0.36, z - 0.04, 0.17, f.tints.core, on, true);
      draw.sprite('star', x, y, z - 0.06, 0.42, f.tints.core, on * beat, 0, false);
    }
  },
  // Stars going round the head of someone who does not know where they are.
  dizzy(draw, f) {
    const on = clamp(f.ms / 180);
    // Round the brow and wider than the head: above it are the bar and the names, which would hide them.
    const [y, wide, deep] = [1.62, 0.78, 0.42];
    const big = 0.6 + 0.4 * f.size;
    const at = (a: number): Point => [f.at.x + Math.cos(a) * wide, y + Math.cos(a) * 0.1, f.at.z + Math.sin(a) * deep - 0.15];
    for (let i = 0; i < 3; i++) {
      const a = (i / 3) * TAU + f.ms / 300;
      const near = 0.5 - 0.5 * Math.sin(a);
      for (let n = 0; n < 5; n++) {
        strand(draw, at(a - n * 0.17), at(a - (n + 1) * 0.17), 0.13 * big, f.tints.gold, on * (0.3 + 0.5 * near) * (1 - n / 5), true);
      }
      const [x, high, z] = at(a);
      const size = (0.4 + 0.2 * near) * big;
      const turn = Math.sin(f.ms / 200 + i) * 0.4;
      draw.sprite('glow', x, high, z, size * 1.5, f.tints.gold, 0.45 * on * (0.5 + 0.5 * near));
      draw.sprite('star', x, high, z - 0.03, size, i % 2 ? f.tints.gold : f.tints.core, (0.75 + 0.25 * near) * on, turn, false);
    }
  },
  // A knife from the hand to the target, on a way of its own, that stays stuck for a while. `fly` is how much of
  // its time it is on its way.
  knife(draw, f) {
    const fly = f.extra.fly ?? 0.2;
    const k = part(f.u, 0, fly);
    const out = 1 - part(f.u, 0.75, 1);
    const p = arc(f, k, f.extra.height ?? 0.25);
    const q = arc(f, Math.max(0, k - 0.12), f.extra.height ?? 0.25);
    const before = arc(f, 0.9, f.extra.height ?? 0.25);
    const end = arc(f, 1, f.extra.height ?? 0.25);
    const way = k < 1 ? Math.atan2((p.z - q.z) * 0.8 + p.y - q.y, p.x - q.x) : Math.atan2((end.z - before.z) * 0.8 + end.y - before.y, end.x - before.x);
    const size = 0.78 * f.size;
    if (k < 1) {
      draw.beam(q.x, q.y, q.z, p.x, p.y, p.z, 0.2 * f.size, f.color, 0.8, true);
      draw.sprite('knife', p.x, p.y, p.z - 0.05, size, f.tints.steel, 1, way - Math.PI / 2, false);
      return;
    }
    const x = f.at.x + (f.nth - (f.of - 1) / 2) * 0.2 - Math.cos(way) * 0.22 * f.size;
    const y = 0.85 + 0.32 * noise(f.nth + 3) - Math.sin(way) * 0.22 * f.size;
    const v = part(f.u, fly, fly + 0.2);
    const quiver = Math.sin(f.ms / 16) * 0.16 * (1 - v);
    draw.sprite('knife', x, y, f.at.z - 0.42, size, f.tints.steel, out, way - Math.PI / 2 + quiver, false);
    draw.sprite('spark', f.at.x + (x - f.at.x) * 0.4, y, f.at.z - 0.5, 0.7 * f.size * (1 - v), f.tints.steel, 1 - v, f.nth);
  },
  // The body slipping round to the side of the target and back.
  sidle(draw, f) {
    if (f.unitId === null) return;
    const [dx, dz] = heading(f.from, f.to);
    const k = swell(f.u) * f.size;
    draw.unit(f.unitId, { dx: (dx * 0.55 - dz * 0.75) * k, dz: (dz * 0.55 + dx * 0.75) * k, tilt: 0.3 * swell(f.u) });
  },
  // A short level cut, there and gone, and the thin line it leaves.
  slit(draw, f) {
    const y = 1.68;
    // A thin line is lost first when all is made smaller, so it gives up less than the rest.
    const wide = 0.5 + 0.5 * f.size;
    // The blade goes away from whoever holds it, so that nothing of it is lost behind them.
    const away = toward(f)[0] < 0 ? -1 : 1;
    const g = easeOut(part(f.u, 0, 0.16));
    const out = 1 - easeIn(part(f.u, 0.22, 0.62));
    const half = 1.2 * wide;
    const z = f.at.z - 0.5;
    const at = (k: number): Point => [f.at.x - away * (half - 2 * half * k), y + 0.2 - 0.42 * k + 0.12 * Math.sin(k * Math.PI), z];
    // Dark behind it, for much of what is cut is as pale as the blade.
    for (let i = 0; i < 8; i++) {
      strand(draw, at((i / 8) * g), at(((i + 1) / 8) * g), 0.62 * wide * (0.3 + 0.7 * (i / 8)), f.tints.black, 0.75 * out, true);
    }
    trail(draw, { ...f, color: f.tints.steel }, at, g, 0.5 * wide, out);
    const [tx, ty, tz] = at(g);
    draw.sprite('spark', tx, ty, tz - 0.05, 0.6 * wide * out, f.tints.white, 1 - part(f.u, 0.12, 0.4), f.u * 4);
    // What is left where it went through.
    const left = part(f.u, 0.1, 0.25) * (1 - easeIn(part(f.u, 0.6, 1)));
    if (left > 0) strand(draw, at(0.36), at(0.66), 0.17 * wide, f.tints.down, left, true);
    // Drops in one thin arc after the blade, few and small.
    const v = part(f.u, 0.06, 0.8);
    if (v <= 0 || v >= 1) return;
    let last: Point | null = null;
    for (let i = 0; i < 9; i++) {
      const k = i / 8;
      const go = v * (0.5 + 1.1 * k);
      const next: Point = [f.at.x + away * half * (0.2 + 1.1 * go), y + 0.05 + 0.6 * go - 0.75 * go * go * v, z];
      if (last) strand(draw, last, next, 0.32 * wide * (1 - 0.5 * k), f.tints.down, 1 - easeIn(v), true);
      last = next;
    }
  },
  // Short lines of wind left behind something quick.
  gust(draw, f) {
    const head = easeOut(part(f.u, 0, 0.5));
    const [dx, dz] = heading(f.from, f.at);
    for (let i = 0; i < 5; i++) {
      const side = (noise(f.seed + i) - 0.5) * 0.7;
      const up = 0.85 + 0.6 * noise(f.seed + i * 3);
      const k = clamp(head - 0.12 * noise(f.seed + i * 5));
      const a = between(f.from, f.at, Math.max(0, k - 0.24));
      const b = between(f.from, f.at, k);
      draw.beam(a.x - dz * side, up, a.z + dx * side, b.x - dz * side, up, b.z + dx * side, 0.07 * f.size, i % 2 ? f.tints.steel : f.color, 0.75 * (1 - f.u));
    }
  },
  // Fire blown from the hands in a widening fan, the far end reached last.
  spew(draw, f) {
    const [dx, dz] = across(f);
    const far = Math.hypot(f.to.x - f.from.x, f.to.z - f.from.z) + 0.5;
    const mid = Math.atan2(dz, dx);
    const n = 72;
    for (let i = 0; i < n; i++) {
      const born = (i / n) * 0.58;
      const v = part(f.u, born, born + 0.42);
      if (v <= 0 || v >= 1) continue;
      const a = mid + (noise(f.seed + i * 3) - 0.5) * 1.25;
      const r = 0.45 + (far - 0.45) * easeOut(v);
      lick(draw, f, f.from.x + Math.cos(a) * r, 1 - 0.45 * v + 0.2 * noise(i), f.from.z + Math.sin(a) * r - 0.05,
        (0.5 + 0.8 * v) * f.size, 0.14 + 0.62 * v, 1, Math.cos(a) * -0.9, 0.35);
    }
    const on = clamp(f.u * 8) * (1 - part(f.u, 0.6, 0.85));
    const lit = { x: f.from.x + dx * far * 0.55, z: f.from.z + dz * far * 0.55 };
    draw.sprite('glow', f.from.x + dx * 0.5, 1, f.from.z + dz * 0.5 - 0.1, 0.8 * f.size, f.tints.core, on);
    draw.shine(lit.x, 0.9, lit.z, f.color, 1.5 * on);
  },
  // A shaft of light that comes down slanting on someone, strands of it winding together.
  ray(draw, f) {
    const head = easeIn(part(f.u, 0, 0.35));
    const out = 1 - easeIn(part(f.u, 0.4, 1));
    const tall = 1.9;
    const at = (k: number): Point => {
      const p = between(f.from, f.at, k);
      return [p.x, 1 + (1 - k) * tall * 0.35, p.z];
    };
    const [dx, dz] = toward(f);
    const [a, b] = [at(Math.max(0, head - 0.85)), at(head)];
    draw.beam(...a, ...b, 0.75 * f.size, f.color, 0.75 * out);
    draw.beam(...a, ...b, 0.2 * f.size, blend(f.color, f.tints.white, 0.6), out, true);
    for (const turn of [0, Math.PI]) {
      let last: Point | null = null;
      for (let i = 0; i <= 18; i++) {
        const k = (i / 18) * head;
        const [x, y, z] = at(k);
        const w = turn + k * 14 - f.ms / 70;
        const r = 0.34 * f.size * Math.sin(Math.PI * Math.min(1, k + 0.15));
        const next: Point = [x - dz * Math.cos(w) * r, y + Math.sin(w) * r, z + dx * Math.cos(w) * r];
        if (last) strand(draw, last, next, 0.11 * f.size, f.tints.gold, 0.9 * out);
        last = next;
      }
    }
    draw.sprite('glow', b[0], b[1], b[2] - 0.1, 0.95 * f.size, f.color, 0.9 * out);
    draw.shine(b[0], b[1], b[2] - 0.3, f.color, 1.4 * out);
  },
  // Someone marked: a ring of light that closes on them and turns, with four points looking inward.
  halo(draw, f) {
    const close = easeOut(part(f.u, 0, 0.25));
    const on = clamp(f.u * 10) * (1 - part(f.u, 0.7, 1));
    const r = (1.7 - 0.85 * close) * f.size;
    draw.ring(f.at.x, f.at.z, r * 1.25, f.color, 0.8 * on, f.ms / 1000);
    for (let i = 0; i < 4; i++) {
      const a = (i / 4) * TAU + 0.785 + (1 - close) * 1.5 + f.ms / 1600;
      const [x, z] = [Math.cos(a), Math.sin(a)];
      draw.beam(f.at.x + x * r * 1.35, 0.12, f.at.z + z * r * 1.35, f.at.x + x * r * 0.8, 0.12, f.at.z + z * r * 0.8, 0.2 * f.size, f.color, on);
    }
    for (let i = 0; i < 18; i++) {
      const [a, b] = [(i / 18) * TAU, ((i + 1) / 18) * TAU];
      const at = (w: number): Point => [f.at.x + Math.cos(w) * 0.42, 2.05 + Math.sin(w) * 0.13, f.at.z + 0.1];
      strand(draw, at(a), at(b), 0.08, f.color, on);
    }
    draw.shine(f.at.x, 1.4, f.at.z - 0.4, f.color, 0.6 * on);
  },
  // A hand of dark power that reaches over and closes on them.
  touch(draw, f) {
    const reach = easeIn(part(f.u, 0, 0.45));
    const out = 1 - part(f.u, 0.6, 1);
    const p = between(f.from, f.at, 0.25 + 0.75 * reach);
    const [dx, dz] = toward(f);
    const way = Math.atan2(dz * 0.8, dx) - Math.PI / 2;
    const size = 1.35 * f.size * (0.7 + 0.3 * reach) * (1 - 0.25 * part(f.u, 0.45, 0.6));
    for (let i = 0; i < 6; i++) {
      const q = between(f.from, p, 0.35 + i * 0.12);
      draw.sprite('smoke', q.x, 1.05 + 0.1 * Math.sin(f.ms / 90 + i), q.z, (0.45 + 0.08 * i) * f.size, f.tints.shadow, 0.8 * out, i + f.u, false);
    }
    draw.sprite('glow', p.x, 1.1, p.z - 0.4, size * 1.35, f.color, 0.7 * out);
    draw.sprite('hand', p.x, 1.1, p.z - 0.45, size * 1.12, f.color, out, way, false);
    draw.sprite('hand', p.x, 1.1, p.z - 0.47, size, f.tints.black, 0.9 * out, way, false);
    draw.shine(p.x, 1.1, p.z - 0.5, f.color, 0.7 * out);
  },
  // Dark veins that spread over a body from one point, and die away.
  blight(draw, f) {
    const g = easeOut(part(f.u, 0, 0.4));
    const out = 1 - part(f.u, 0.5, 1);
    const z = f.at.z - 0.48;
    draw.stain(f.at.x, f.at.z, 0.95 * f.size * g, f.tints.shadow, 0.75 * out);
    draw.sprite('smoke', f.at.x, 0.95, z + 0.05, 1.25 * f.size * (0.5 + 0.5 * g), f.tints.shadow, 0.5 * out, f.u, false);
    for (let i = 0; i < 8; i++) {
      let a = (i / 8) * TAU + noise(f.seed + i) * 0.5;
      let [x, y] = [f.at.x, 1];
      for (let n = 0; n < 4; n++) {
        const v = part(g, n / 4, (n + 1) / 4);
        if (v <= 0) break;
        const long = (0.13 + 0.12 * noise(f.seed + i * 5 + n)) * f.size * v;
        const [nx, ny] = [x + Math.cos(a) * long, y + Math.sin(a) * long * 1.35];
        for (let s = 0; s < 3; s++) draw.sprite('glow', x + (nx - x) * (s / 3), y + (ny - y) * (s / 3), z - 0.01, 0.2 * f.size, f.tints.black, 0.85 * out, 0, false);
        draw.beam(x, y, z - 0.03, nx, ny, z - 0.03, 0.12 * (1 - n * 0.18) * f.size, f.color, out, true);
        [x, y] = [nx, ny];
        a += (noise(f.seed + i * 11 + n) - 0.5) * 1.5;
      }
    }
    for (let i = 0; i < 6; i++) {
      const k = (f.u * 1.4 + noise(f.seed + i)) % 1;
      draw.sprite('smoke', f.at.x + (noise(f.seed + i * 3) - 0.5) * 0.9, 0.6 + k * 1.3, z, 0.4 * f.size, blend(f.color, f.tints.soot, 0.6), 0.55 * swell(k) * out, k, false);
    }
  },
  // Light let fall on someone from above, softly, down to their feet.
  shower(draw, f) {
    const on = clamp(f.u * 7) * (1 - part(f.u, 0.65, 1));
    draw.beam(f.at.x, 3.3, f.at.z + 0.1, f.at.x, 0.1, f.at.z + 0.1, 1.25 * f.size, f.color, 0.3 * on);
    for (let i = 0; i < 20 * f.count; i++) {
      const born = 0.55 * noise(f.seed + i);
      const v = part(f.u, born, born + 0.45);
      if (v <= 0 || v >= 1) continue;
      const a = noise(f.seed + i * 3) * TAU;
      const r = (0.2 + 0.5 * noise(f.seed + i * 5)) * f.size;
      const [x, y, z] = [f.at.x + Math.cos(a + v) * r, 3 - 2.85 * v, f.at.z + Math.sin(a + v) * r * 0.8 - 0.15];
      draw.beam(x, y + 0.32, z, x, y, z, 0.05, f.color, 0.6 * swell(v));
      draw.sprite(i % 3 ? 'glow' : 'spark', x, y, z, (i % 3 ? 0.15 : 0.24) * f.size, i % 2 ? f.color : f.tints.core, swell(v));
    }
    draw.shine(f.at.x, 1.8, f.at.z - 0.3, f.color, 0.8 * on);
  },
  // A blade twirled in one long ribbon that crosses itself, notes coming off its edge.
  ribbon(draw, f) {
    const [dx, dz] = toward(f);
    const at = (k: number): Point => {
      const a = k * TAU * 1.5 + 0.6;
      const [side, up] = [Math.sin(a) * 1.25 * f.size, Math.sin(a * 2) * 0.5 * f.size];
      return [f.at.x - dx * 0.45 + side * 0.95, 1.1 + up + 0.25 * k, f.at.z - dz * 0.45 + dx * side * 0.3 - 0.35];
    };
    const reach = smooth(part(f.u, 0, 0.62));
    const out = 1 - easeIn(part(f.u, 0.6, 1));
    trail(draw, f, at, reach, 0.42 * f.size, out, 0.62);
    trail(draw, { ...f, color: f.tints.gold }, (k) => {
      const [x, y, z] = at(k);
      return [x, y - 0.2 * f.size, z + 0.02];
    }, Math.max(0, reach - 0.03), 0.16 * f.size, out * 0.9, 0.55);
    const [hx, hy, hz] = at(reach);
    draw.sprite('spark', hx, hy, hz - 0.1, 0.55 * f.size * out, f.tints.white, out, f.u * 6);
    draw.shine(hx, hy, hz, f.color, 0.7 * out);
    for (let i = 0; i < 6; i++) {
      const k = (i + 0.7) / 6;
      const v = part(f.u, k * 0.6, k * 0.6 + 0.38);
      if (v <= 0 || v >= 1) continue;
      const [x, y, z] = at(k);
      draw.sprite('note', x + (x - f.at.x) * 0.35 * v, y + 0.75 * v, z - 0.1, 0.44 * f.size, i % 2 ? f.tints.gold : f.color, swell(v) * 1.2, Math.sin(v * 5 + i) * 0.3, false);
    }
  },
  // Sound going out from someone on every side: arcs of it one behind another, bending the air.
  boom(draw, f) {
    const reach = 2.7 * f.size;
    for (let ring = 0; ring < 3; ring++) {
      const v = part(f.u, ring * 0.12, 0.6 + ring * 0.13);
      if (v <= 0 || v >= 1) continue;
      const r = 0.4 + reach * easeOut(v);
      const out = (1 - v) ** 1.1;
      for (let i = 0; i < 6; i++) {
        const mid = (i / 6) * TAU + Math.PI / 6;
        let last: Point | null = null;
        for (let s = 0; s <= 7; s++) {
          const a = mid + (s / 7 - 0.5) * (0.86 - ring * 0.16);
          const next: Point = [f.at.x + Math.cos(a) * r, 0.7, f.at.z + Math.sin(a) * r];
          if (last) {
            strand(draw, last, next, (0.7 - ring * 0.14) * f.size, f.color, out);
            strand(draw, last, next, 0.09 * f.size, blend(f.color, f.tints.white, 0.7), out);
          }
          last = next;
        }
      }
    }
    draw.dome(f.at.x, 0.55, f.at.z, (0.4 + 2.3 * easeOut(f.u)) * f.size, f.color, 0.4 * (1 - f.u));
    draw.sprite('glow', f.at.x, 0.9, f.at.z + 0.1, 2 * f.size, f.color, 0.55 * (1 - part(f.u, 0, 0.3)));
    draw.shine(f.at.x, 1, f.at.z, f.color, 1.4 * (1 - f.u) ** 1.4);
    for (let i = 0; i < 12; i++) {
      const a = (i / 12) * TAU + noise(f.seed + i);
      const r = 0.5 + reach * easeOut(f.u) * 0.85;
      draw.sprite('smoke', f.at.x + Math.cos(a) * r, 0.16, f.at.z + Math.sin(a) * r, 0.5 + 0.6 * f.u, f.tints.smoke, 0.45 * (1 - f.u), a, false);
    }
  },
  // Dim motes that sift down over a cell and lie there a moment.
  drizzle(draw, f) {
    const pale = blend(f.color, f.tints.core, 0.45);
    draw.stain(f.at.x, f.at.z, 0.95 * f.size, blend(f.color, f.tints.soot, 0.7), 0.5 * swell(f.u));
    for (let i = 0; i < 18 * f.count; i++) {
      const born = 0.45 * noise(f.seed + i);
      const v = part(f.u, born, born + 0.55);
      if (v <= 0 || v >= 1) continue;
      const fall = Math.min(1, v * 1.5);
      const x = f.at.x + (noise(f.seed + i * 3) - 0.5) * 1.5 + 0.14 * Math.sin(v * 9 + i);
      const z = f.at.z + (noise(f.seed + i * 7) - 0.5) * 1.3;
      const beat = 0.65 + 0.35 * Math.sin(f.ms / 70 + i * 2);
      draw.sprite(i % 4 ? 'glow' : 'spark', x, 2.5 * (1 - fall) + 0.1, z, (0.11 + 0.1 * noise(i)) * f.size, i % 3 ? f.color : pale, clamp(v * 6) * (1 - part(v, 0.75, 1)) * beat);
    }
    draw.sprite('smoke', f.at.x, 1.3 - 0.8 * f.u, f.at.z + 0.1, 1.6 * f.size, blend(f.color, f.tints.soot, 0.45), 0.4 * swell(f.u), f.u, false);
    draw.shine(f.at.x, 0.8, f.at.z, f.color, 0.45 * swell(f.u));
  },
  // The edge of a body shining, so that it cannot hide.
  outline(draw, f) {
    const beat = clamp(f.ms / 300) * (0.75 + 0.25 * Math.sin(f.ms / 320));
    const n = 22;
    for (let i = 0; i < n; i++) {
      const [a, b] = [(i / n) * TAU, ((i + 1) / n) * TAU];
      const at = (w: number): Point => [f.at.x + Math.sin(w) * (0.5 + 0.08 * Math.cos(w)) * f.size, 0.88 + Math.cos(w) * 0.86 * f.size, f.at.z + 0.12];
      strand(draw, at(a), at(b), 0.3, f.color, 0.75 * beat);
      strand(draw, at(a), at(b), 0.07, blend(f.color, f.tints.core, 0.5), beat);
    }
    draw.ring(f.at.x, f.at.z, 0.85 * f.size, f.color, 0.45 * beat, f.ms / 1000);
    for (let i = 0; i < 5; i++) {
      const k = (f.ms / 1300 + noise(f.seed + i)) % 1;
      const a = i * 1.3 + k;
      draw.sprite('glow', f.at.x + Math.cos(a) * 0.55, 0.3 + 1.6 * k, f.at.z + Math.sin(a) * 0.35, 0.11, f.color, swell(k) * beat);
    }
  },
  // Birds round someone, whom they follow. Each leaves the ring for the moment it draws blood and comes back;
  // when it is over they climb away. `tail` is how long that takes.
  flock(draw, f) {
    const birds = 7 * f.count;
    const tail = f.extra.tail ?? 700;
    const gone = part(f.left, 0, tail);
    const begun = f.t - f.ms;
    const dark = f.tints.black;
    const edge = blend(f.tints.steel, f.tints.soot, 0.35);

    const at = (i: number, t: number): { x: number; y: number; z: number } => {
      const ms = t - begun;
      const mid = f.whereIs(f.casterId, t);
      const born = easeOut(part(ms, i * 45, 420 + i * 45));
      const away = easeIn(part(t - (f.t - f.left), 0, tail)) * (f.left > 0 ? 1 : 0);
      const a = (i / birds) * TAU + ms / (430 + 50 * noise(i + 3)) + noise(i) * 0.6;
      const r = (1.3 + 0.35 * noise(i + 11) + 0.12 * Math.sin(ms / 260 + i)) * born + away * 4;
      const p = {
        x: mid.x + Math.cos(a) * r, z: mid.z + Math.sin(a) * r * 0.95,
        y: 1.5 + 0.75 * noise(i + 23) + 0.16 * Math.sin(ms / 190 + i * 2) + away * 4.5,
      };
      for (let k = i; k < f.hits.length; k += birds) {
        const hit = f.hits[k];
        if (Math.abs(t - hit.t) > 380) continue;
        const near = Math.sin((1 - Math.abs(t - hit.t) / 380) * Math.PI / 2) ** 2;
        const prey = f.whereIs(hit.targetId, t);
        p.x += (prey.x - p.x) * near;
        p.z += (prey.z - 0.2 - p.z) * near;
        p.y += (1.15 - p.y) * near;
      }
      return p;
    };
    const { x, z } = f.at;
    draw.stain(x, z, 1.7, f.tints.shadow, 0.4 * clamp(f.ms / 500) * (1 - gone));
    draw.ring(x, z, 1.9, f.color, 0.3 * clamp(f.ms / 500) * (1 - gone), f.ms / 1000);
    for (let i = 0; i < birds; i++) {
      const p = at(i, f.t);
      const q = at(i, f.t - 40);
      const way = Math.atan2((p.z - q.z) * 0.8 + (p.y - q.y) * 0.6, p.x - q.x) - Math.PI / 2;
      const beat = Math.sin(f.t / 42 + i * 2.1) > 0 ? 'crow' : 'crowIn';
      const size = 0.92 * f.size;
      const seen = clamp(f.ms / 200) * (1 - gone);
      draw.sprite(beat, p.x, p.y, p.z, size * 1.14, edge, 0.85 * seen, way, false);
      draw.sprite(beat, p.x, p.y, p.z - 0.02, size, dark, seen, way, false);
    }
    // Where one has just struck, and the feather it lost.
    for (const [k, hit] of f.hits.entries()) {
      const since = f.t - hit.t;
      if (since < 0 || since > 900) continue;
      const prey = f.whereIs(hit.targetId, hit.t);
      if (since < 240) {
        const v = since / 240;
        draw.sprite('spark', prey.x, 1.15, prey.z - 0.3, 0.75 * (1 - v), f.tints.steel, 1 - v, k);
        draw.beam(prey.x - 0.3, 1.35, prey.z - 0.35, prey.x + 0.3, 0.95, prey.z - 0.35, 0.12 * (1 - v), f.tints.steel, 1 - v);
      }
      const v = since / 900;
      draw.sprite('feather', prey.x + Math.sin(v * 7 + k) * 0.35, 1.3 - 1.2 * v, prey.z - 0.3, 0.34, edge, 1 - v ** 3, Math.sin(v * 9 + k), false);
    }
    // Feathers coming down where they were lost, not going along.
    for (let i = 0; i < 6; i++) {
      const fall = 1500 + 400 * noise(i + 5);
      const phase = ((f.ms + noise(i) * fall) % fall) / fall;
      if (f.ms < phase * fall) continue;
      const from = f.whereIs(f.casterId, f.t - phase * fall);
      const a = noise(i + Math.floor((f.ms + noise(i) * fall) / fall) * 7) * TAU;
      draw.sprite('feather', from.x + Math.cos(a) * 1.1 + Math.sin(phase * 8 + i) * 0.22, 1.7 * (1 - phase) + 0.06, from.z + Math.sin(a) * 0.9,
        0.36, i % 2 ? edge : blend(f.tints.steel, f.tints.soot, 0.6), swell(phase) * (1 - gone), Math.sin(phase * 9 + i) * 0.9, false);
    }
  },
  // Feathers thrown out from someone.
  feathers(draw, f) {
    const g = easeOut(f.u);
    for (let i = 0; i < 12 * f.count; i++) {
      const a = noise(f.seed + i) * TAU;
      const r = g * (0.8 + 0.9 * noise(f.seed + i * 3)) * f.size;
      draw.sprite('feather', f.at.x + Math.cos(a) * r, 1.4 + 0.9 * Math.sin(f.u * 2.6) * noise(f.seed + i * 5) - 1.1 * f.u, f.at.z + Math.sin(a) * r * 0.8,
        0.4, blend(f.tints.steel, f.tints.soot, i % 2 ? 0.35 : 0.65), 1 - easeIn(f.u), a + f.u * 5, false);
    }
  },
  // Fire on someone who burns: a few low tongues, and with every one more on them higher, nearer to white.
  alight(draw, f) {
    const much = clamp((f.stacks - 1) / 2);
    const flame = { ...f, nature: 'fire' };
    const on = clamp(f.ms / 250);
    const tongues = 2 + Math.min(6, f.stacks);
    for (let i = 0; i < tongues; i++) {
      const a = (i / tongues) * TAU + 0.5;
      const phase = (f.ms / (430 - 90 * much) + noise(f.seed + i)) % 1;
      // Round their feet, and higher only beside and behind them, so that who it is stays to be seen.
      const behind = Math.sin(a) > -0.3;
      lick(draw, flame, f.at.x + Math.cos(a) * 0.56, 0.28 + (0.3 + (behind ? 0.9 * much : 0)) * phase + (behind ? 0.5 * much * noise(i + 4) : 0),
        f.at.z + Math.sin(a) * 0.42, (0.5 + 0.36 * much) * (0.8 + 0.4 * noise(i + 9)) * f.size, phase, on, Math.cos(a) * -0.2, 0.6);
    }
    if (much > 0) {
      draw.sprite('glow', f.at.x, 0.8, f.at.z + 0.25, (1.2 + 0.7 * much) * f.size, f.tints.ember, 0.35 * much * on);
      for (let i = 0; i < f.stacks; i++) {
        const phase = (f.ms / 700 + noise(f.seed + i * 13)) % 1;
        draw.sprite('glow', f.at.x + Math.sin(i * 2.3 + phase * 4) * 0.45, 0.5 + phase * 1.7, f.at.z, 0.09, f.tints.core, (1 - phase) * on);
      }
      draw.shine(f.at.x, 0.8, f.at.z - 0.3, f.tints.ember, 0.5 * much * on);
    }
  },
  // Fire on someone drawn in to one hard point.
  implode(draw, f) {
    const k = easeIn(f.u);
    for (let i = 0; i < 12; i++) {
      const a = (i / 12) * TAU + k * 1.4;
      const r = (1 - k) * 1.35 * f.size;
      lick(draw, f, f.at.x + Math.cos(a) * r, 0.95 + Math.sin(a) * r * 0.75, f.at.z - 0.2, (0.62 - 0.3 * k) * f.size, 0.2 + 0.25 * noise(i), 0.9, a + Math.PI / 2, 0.3);
      draw.beam(f.at.x + Math.cos(a) * r * 1.5, 0.95 + Math.sin(a) * r * 1.1, f.at.z - 0.22, f.at.x + Math.cos(a) * r * 0.8,
        0.95 + Math.sin(a) * r * 0.6, f.at.z - 0.22, 0.07 * f.size, f.tints.ember, k);
    }
    draw.sprite('glow', f.at.x, 0.95, f.at.z - 0.3, (0.3 + 0.6 * k) * f.size, f.tints.core, k);
    draw.shine(f.at.x, 1, f.at.z - 0.4, f.color, k);
  },
  // Ash let go over a place: pale flakes that drift aside as they sink, a few still glowing.
  ash(draw, f) {
    for (let i = 0; i < 20 * f.count; i++) {
      const a = noise(f.seed + i) * TAU;
      const r = (0.25 + 1.15 * noise(f.seed + i * 3)) * easeOut(part(f.u, 0, 0.35)) * f.size;
      const high = 0.9 + 1.2 * noise(f.seed + i * 5);
      const y = high * (1 - 0.8 * f.u) + 0.5 * Math.sin(part(f.u, 0, 0.4) * Math.PI);
      const hot = i % 5 === 0;
      draw.sprite(hot ? 'glow' : 'feather', f.at.x + Math.cos(a) * r + 0.45 * f.u + 0.12 * Math.sin(f.u * 9 + i), y,
        f.at.z + Math.sin(a) * r * 0.7, hot ? 0.13 : 0.26 + 0.14 * noise(i), hot ? f.tints.ember : blend(f.tints.steel, f.tints.smoke, i % 2 ? 0.3 : 0.7),
        (hot ? 1 - part(f.u, 0.2, 0.6) : 0.85 * (1 - part(f.u, 0.6, 1))) * clamp(f.u * 12), a + f.u * 4, hot);
    }
    puffs(draw, f, 7, 0.8, 1.5, blend(f.tints.smoke, f.tints.soot, 0.5), 0.45);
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
