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
/** How long a blow is wound up and followed through; the wind-up is cut short when there is no room. */
export const WINDUP_MS = 300;
export const CAST_WINDUP_MS = 350;
export const RECOVER_MS = 350;
export const FLINCH_MS = 300;

export interface Walk {
  start: number;
  end: number;
  from: Cell;
  to: Cell;
  style: string;
}

/** Something a unit is seen doing; `impact` is the time of its event. */
export interface Action {
  /** attack and dual go by the weapon; offHand is the other hand alone; cast is a skill going off. */
  kind: 'attack' | 'dual' | 'offHand' | 'cast';
  start: number;
  impact: number;
  end: number;
}

/** The wait of a skill with a cast time, until it goes off or is broken off. */
export interface Channel {
  start: number;
  end: number;
}

export interface Track {
  id: number;
  side: Side;
  spawnT: number;
  spawnCell: Cell;
  /** When it fell and has not come back since. */
  deathT: number | null;
  /** The times it came back after falling, in order. */
  returns: { died: number; t: number; cell: Cell }[];
  walks: Walk[];
  /** What it faces from each moment on, in time order. */
  turns: { t: number; facing: number }[];
  actions: Action[];
  channels: Channel[];
  /** When it was hurt. */
  hurts: number[];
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
      // A companion that comes back is the same unit: what it did before stays.
      const back = tracks.get(e.unitId!);
      if (back) {
        back.returns.push({ died: back.deathT ?? e.t, t: e.t, cell: e.cell! });
        back.deathT = null;
        back.turns.push({ t: e.t, facing: e.facing! });
        continue;
      }
      tracks.set(e.unitId!, {
        id: e.unitId!, side: e.side!, spawnT: e.t, spawnCell: e.cell!, deathT: null, returns: [], walks: [],
        turns: [{ t: e.t, facing: e.facing! }], actions: [], channels: [], hurts: [],
      });
      continue;
    }
    if (e.type === 'damage') tracks.get(e.targetId!)?.hurts.push(e.t);
    const track = tracks.get(e.unitId!);
    if (!track) continue;
    // What an item sends out turns nobody.
    if (e.facing !== undefined && e.type !== 'autoCast') track.turns.push({ t: e.t, facing: e.facing });
    if (e.type === 'move' || e.type === 'jump' || e.type === 'mobility') {
      const ms = e.type === 'move' ? e.durationMs! : MOVE_SHOW_MS;
      const style = e.type === 'move' ? 'walk' : e.type === 'jump' ? 'leap' : e.style!;
      track.walks.push({ start: e.t, end: e.t + ms, from: e.from!, to: e.to!, style });
    } else if (e.type === 'death') {
      track.deathT = e.t;
      for (const channel of track.channels) channel.end = Math.min(channel.end, e.t);
    } else if (e.type === 'basicAttack' || e.type === 'offHandAttack' || e.type === 'cast') {
      act(track, e.type, e.t);
    } else if (e.type === 'castStart') {
      track.channels.push({ start: e.t, end: e.t + e.castMs! });
    } else if (e.type === 'castInterrupted') {
      const channel = track.channels[track.channels.length - 1];
      if (channel) channel.end = Math.min(channel.end, e.t);
    }
  }
  return { board, tracks, start: -INTRO_MS, end: durationMs + FALL_MS + SINK_AFTER_MS };
}

// One thing at a time: a skill wins over a plain blow of the same moment, and two hands swing together.
function act(track: Track, type: string, t: number): void {
  const last = track.actions[track.actions.length - 1];
  if (last && last.impact === t) {
    if (type === 'cast') last.kind = 'cast';
    else if (type === 'offHandAttack' && last.kind === 'attack') last.kind = 'dual';
    return;
  }
  const kind = type === 'cast' ? 'cast' : type === 'offHandAttack' ? 'offHand' : 'attack';
  const windup = kind === 'cast' ? CAST_WINDUP_MS : WINDUP_MS;
  const since = track.returns[track.returns.length - 1]?.t ?? track.spawnT;
  const start = Math.max(t - windup, last?.impact ?? -INTRO_MS, since > 0 ? since : -INTRO_MS);
  track.actions.push({ kind, start, impact: t, end: t + RECOVER_MS });
}

export interface Clip {
  /**
   * idle, walk, run, leap, die, hit or channel, which the page's data names an animation for; or attack,
   * dual, offHand or cast, which go by `phase`.
   */
  name: string;
  /** Milliseconds into it. */
  time: number;
  /** For an action: 0 to 1 winding up to the moment it lands, 1 to 2 following through. */
  phase?: number;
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
  const back = track.returns[lastAt(track.returns, t, (r) => r.t)];
  // Nothing walked since it last came in: it stands where it came in.
  if (i < 0 || (back && track.walks[i].start < back.t)) {
    return { ...cellPoint(back?.cell ?? track.spawnCell, timeline.board), y: 0, walk: null };
  }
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
  const r = lastAt(track.returns, t, (back) => back.t);
  const since = r < 0 ? track.spawnT : track.returns[r].t;
  if (since > 0) pose.y += -2 * (1 - clamp((t - since) / APPEAR_MS));
  if (at.walk) {
    const name = at.walk.style === 'leap' ? 'leap' : at.walk.style === 'walk' ? 'walk' : 'run';
    pose.clip = { name, time: t - at.walk.start };
    if (at.walk.style === 'blink') {
      pose.visible &&= (t - at.walk.start) / (at.walk.end - at.walk.start) < 0.3 ||
        (t - at.walk.start) / (at.walk.end - at.walk.start) > 0.7;
    }
  }
  pose.over = overlay(track, t);
  // The fall that ends the time it is in at t.
  const died = track.returns[r + 1]?.died ?? track.deathT;
  if (died !== null && t >= died) {
    pose.over = null;
    const down = t - died;
    pose.clip = { name: 'die', time: down };
    pose.y -= 1.5 * clamp((down - SINK_AFTER_MS) / SINK_MS);
    pose.visible &&= down < SINK_AFTER_MS + SINK_MS;
  }
  return pose;
}

// What is mixed over standing or walking at t: an action, the wait of a cast, or a flinch.
function overlay(track: Track, t: number): (Clip & { weight: number }) | null {
  // The latest action that has started; one that starts takes over from the one still following through.
  const action = track.actions[lastAt(track.actions, t, (a) => a.start)];
  if (action && t <= action.end) {
    const winding = t < action.impact;
    const phase = winding
      ? (t - action.start) / (action.impact - action.start)
      : 1 + (t - action.impact) / (action.end - action.impact);
    const weight = winding
      ? clamp((t - action.start) / Math.max(1, Math.min(BLEND_MS, action.impact - action.start)))
      : clamp((action.end - t) / BLEND_MS);
    return { name: action.kind, time: t - action.start, phase, weight };
  }
  const channel = track.channels[lastAt(track.channels, t, (c) => c.start)];
  if (channel && t < channel.end) {
    return { name: 'channel', time: t - channel.start, weight: clamp((t - channel.start) / BLEND_MS) };
  }
  const hurt = track.hurts[lastAt(track.hurts, t, (time) => time)];
  if (hurt !== undefined && t - hurt < FLINCH_MS) {
    return { name: 'hit', time: t - hurt, weight: 0.8 * clamp((hurt + FLINCH_MS - t) / BLEND_MS) };
  }
  return null;
}
