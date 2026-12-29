// How a skill looks when an item sends it out, or when it goes out again by itself: smaller and shorter, put
// where the rules start it, with a spark on the item, and with nothing that moves the one who wears it.

import { facingYaw } from '../hex';
import type { Place } from './pieces';
import type { Slot, Step } from './script';

/** How large and how long against the skill used by choice. */
export const ITEM_SCALE = 0.7;
/** The blow that set the item off is seen first, and what the item does lands this long after it. */
export const ITEM_LAG_MS = 150;
/** Between one copy and the next, so that they can be counted. */
export const COPY_GAP_MS = 110;
/** An item that works more often than this sparks once. */
export const SPARK_GAP_MS = 250;
const SPARK_MS = 380;
/** How far apart the ways of two shots of one use lie at their widest. */
const BEND = 1.5;
const SHOTS = new Set(['bolt', 'arrow']);

/** What moves the body of whoever acts, gathers in its hands, or shakes the whole picture. */
const OWN = new Set(['crouch', 'raise', 'lunge', 'vanish', 'arrive', 'ghosts', 'gather', 'skyward', 'shake', 'sidle']);

export const bodiless = (steps: readonly Step[]): Step[] => steps.filter((step) => !OWN.has(step.p));

export const smaller = (steps: readonly Step[]): Step[] => steps.map((step) => ({
  ...step,
  at: Math.round(step.at * ITEM_SCALE),
  ms: Math.round(step.ms * ITEM_SCALE),
  size: (step.size ?? 1) * ITEM_SCALE,
  ...(step.stagger === undefined ? {} : { stagger: step.stagger * ITEM_SCALE }),
  ...(step.spread === undefined ? {} : { spread: step.spread * ITEM_SCALE }),
}));

/** The spark on the item itself, `at` before the picture lands. */
export function spark(slot: Slot, facing: number, at: number): Step {
  const yaw = facingYaw(facing);
  return {
    p: 'glint', on: 'land', at, ms: SPARK_MS, y: slot.y,
    dx: Math.cos(yaw) * slot.side + Math.sin(yaw) * slot.front,
    dz: -Math.sin(yaw) * slot.side + Math.cos(yaw) * slot.front,
  };
}

/** The nth shot of several, from the tip of the item, on a way of its own. */
export function parted(steps: readonly Step[], nth: number, of: number, slot: Slot, facing: number): Step[] {
  const tip = spark(slot, facing, 0);
  return steps.map((step) => (SHOTS.has(step.p) ? {
    ...step, bend: (nth - (of - 1) / 2) * BEND, sx: tip['dx'], sy: slot.y + (slot.tip ?? 0), sz: tip['dz'],
  } : step));
}

/** Where a picture ends that goes nowhere: a little further on, away from the one who wears the item. */
export function onward(holder: Place, start: Place): Place {
  const long = Math.hypot(start.x - holder.x, start.z - holder.z) || 1;
  return { x: start.x + ((start.x - holder.x) / long) * 0.8, z: start.z + ((start.z - holder.z) / long) * 0.8 };
}
