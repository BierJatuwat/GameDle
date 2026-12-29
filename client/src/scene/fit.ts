// How far back the camera must be for everything to be in view, whatever the shape of the window.

import { boardExtent } from '../replay/hex';
import type { Board } from '../replay/types';

export type Vec = [number, number, number];

const dot = (a: Vec, b: Vec): number => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

/**
 * The distance from the target, looking down by `pitch` from behind (towards +z), at which every point is
 * inside a view of vertical angle `fov` and width/height `aspect`, keeping `margin` of the view clear.
 */
export function fitDistance(
  points: readonly Vec[], target: Vec, pitch: number, fov: number, aspect: number, margin = 0.04,
): number {
  const forward: Vec = [0, -Math.sin(pitch), Math.cos(pitch)];
  const up: Vec = [0, Math.cos(pitch), Math.sin(pitch)];
  const tall = Math.tan(fov / 2) * (1 - margin);
  const wide = tall * aspect;
  let distance = 0;
  for (const point of points) {
    const from: Vec = [point[0] - target[0], point[1] - target[1], point[2] - target[2]];
    const along = dot(from, forward);
    distance = Math.max(distance, Math.abs(from[0]) / wide - along, Math.abs(dot(from, up)) / tall - along);
  }
  return distance;
}

/** The corners that must be in view: the board, with room for what stands on it and is written over it. */
export function framing(board: Board, tight: boolean): Vec[] {
  const extent = boardExtent(board);
  const { x } = extent;
  const points: Vec[] = [];
  for (const side of [-x, x]) {
    points.push([side, 0, -extent.z], [side, 0, extent.z], [side, tight ? 2.2 : 2.6, extent.z], [side, 2.2, -extent.z]);
  }
  return points;
}

/** Height over width of the flat outline of the points seen from that pitch, leaving perspective aside. */
export function shapeOf(points: readonly Vec[], pitch: number): number {
  const up = points.map(([, y, z]) => y * Math.cos(pitch) + z * Math.sin(pitch));
  const across = points.map(([x]) => x);
  return (Math.max(...up) - Math.min(...up)) / (Math.max(...across) - Math.min(...across));
}
