// The whole fight laid out in time, so that the picture at any moment comes from that moment alone:
// playing, seeking and going backwards all ask the same question and get the same answer.
// The time of an event is when it takes effect; what leads up to it starts earlier.

import { cellPoint, facingYaw, type Point } from './hex';
import { MOVE_SHOW_MS } from './state';
import type { Board, Cell, FightEvent, Side } from './types';

/** How long the armies stand ready before the first moment of the fight. */
export const INTRO_MS = 800;
export const TURN_MS = 120;
export const BLEND_MS = 150;
export const APPEAR_MS = 300;
export const FALL_MS = 900;
export const SINK_AFTER_MS = 1800;
export const SINK_MS = 500;

export interface Walk {
  start: number;
  end: number;
  from: Cell;
  to: Cell;
  style: string;
}

export interface Track {
  id: number;
  side: Side;
  spawnT: number;
  spawnCell: Cell;
  deathT: number | null;
  walks: Walk[];
  /** What it faces from each moment on, in time order. */
  turns: { t: number; facing: number }[];
}

export interface Timeline {
  board: Board;
  tracks: Map<number, Track>;
  start: number;
  end: number;
}

export function buildTimeline(events: readonly FightEvent[], board: Board, durationMs: number): Timeline {
  const tracks = new Map<number, Track>();
  for (const e of events) {
    if (e.type === 'spawn') {
      tracks.set(e.unitId!, {
        id: e.unitId!, side: e.side!, spawnT: e.t, spawnCell: e.cell!, deathT: null, walks: [],
        turns: [{ t: e.t, facing: e.facing! }],
      });
      continue;
    }
    const track = tracks.get(e.unitId!);
    if (!track) continue;
    if (e.facing !== undefined) track.turns.push({ t: e.t, facing: e.facing });
    if (e.type === 'move' || e.type === 'jump' || e.type === 'mobility') {
      const ms = e.type === 'move' ? e.durationMs! : MOVE_SHOW_MS;
      const style = e.type === 'move' ? 'walk' : e.type === 'jump' ? 'leap' : e.style!;
      track.walks.push({ start: e.t, end: e.t + ms, from: e.from!, to: e.to!, style });
    } else if (e.type === 'death') {
      track.deathT = e.t;
    }
  }
  return { board, tracks, start: -INTRO_MS, end: durationMs + FALL_MS + SINK_AFTER_MS };
}

export interface Clip {
  /** idle, walk, run, leap or die; the page's data says which animation each is. */
  name: string;
  /** Milliseconds into it. */
  time: number;
}

export interface Pose {
  visible: boolean;
  x: number;
  y: number;
  z: number;
  yaw: number;
  clip: Clip;
  /** A second clip mixed over the first, by weight 0-1. */
  over: (Clip & { weight: number }) | null;
}

const clamp = (v: number): number => Math.max(0, Math.min(1, v));

// The last entry at or before t of a list in time order.
function lastAt<T>(list: readonly T[], t: number, time: (item: T) => number): number {
  let low = 0;
  let high = list.length;
  while (low < high) {
    const mid = (low + high) >> 1;
    if (time(list[mid]) <= t) low = mid + 1;
    else high = mid;
  }
  return low - 1;
}

function turnTo(from: number, to: number, part: number): number {
  const full = 2 * Math.PI;
  const delta = ((((to - from) % full) + full + Math.PI) % full) - Math.PI;
  return from + delta * part;
}

export function yawAt(track: Track, t: number): number {
  const i = Math.max(0, lastAt(track.turns, t, (turn) => turn.t));
  const yaw = facingYaw(track.turns[i].facing);
  if (i === 0) return yaw;
  return turnTo(facingYaw(track.turns[i - 1].facing), yaw, clamp((t - track.turns[i].t) / TURN_MS));
}

/** Where a unit stands at t, on the way between cells when it is moving. */
export function positionAt(timeline: Timeline, track: Track, t: number): Point & { y: number; walk: Walk | null } {
  const i = lastAt(track.walks, t, (walk) => walk.start);
  if (i < 0) return { ...cellPoint(track.spawnCell, timeline.board), y: 0, walk: null };
  const walk = track.walks[i];
  const to = cellPoint(walk.to, timeline.board);
  if (t >= walk.end) return { ...to, y: 0, walk: null };
  const from = cellPoint(walk.from, timeline.board);
  const part = clamp((t - walk.start) / (walk.end - walk.start));
  // A blink is gone for the middle of its time; everything else crosses the ground between.
  const along = walk.style === 'blink' ? (part < 0.5 ? 0 : 1) : part;
  const height = walk.style === 'leap' ? Math.sin(Math.PI * part) * 1.4 : 0;
  return { x: from.x + (to.x - from.x) * along, y: height, z: from.z + (to.z - from.z) * along, walk };
}

export function poseAt(timeline: Timeline, track: Track, t: number): Pose {
  // Before the fight starts, those who are there from the start stand ready.
  const present = t >= track.spawnT || (track.spawnT === 0 && t >= timeline.start);
  const at = positionAt(timeline, track, t);
  const pose: Pose = {
    visible: present, x: at.x, y: at.y, z: at.z, yaw: yawAt(track, t),
    clip: { name: 'idle', time: t - timeline.start }, over: null,
  };
  if (track.spawnT > 0) pose.y += -2 * (1 - clamp((t - track.spawnT) / APPEAR_MS));
  if (at.walk) {
    const name = at.walk.style === 'leap' ? 'leap' : at.walk.style === 'walk' ? 'walk' : 'run';
    pose.clip = { name, time: t - at.walk.start };
    if (at.walk.style === 'blink') {
      pose.visible &&= (t - at.walk.start) / (at.walk.end - at.walk.start) < 0.3 ||
        (t - at.walk.start) / (at.walk.end - at.walk.start) > 0.7;
    }
  }
  if (track.deathT !== null && t >= track.deathT) {
    const since = t - track.deathT;
    pose.clip = { name: 'die', time: since };
    pose.y -= 1.5 * clamp((since - SINK_AFTER_MS) / SINK_MS);
    pose.visible &&= since < SINK_AFTER_MS + SINK_MS;
  }
  return pose;
}
