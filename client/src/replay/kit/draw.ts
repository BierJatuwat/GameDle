// What the effects ask to have drawn at a moment. The 3D side does the drawing; a test can write it down.
// Places are in board units: x to the right, y up, z away from the player's side.

import type { Cell, Side } from '../types';

export type Sprite = 'glow' | 'spark' | 'smoke' | 'flame' | 'note' | 'bubble' | 'flask' | 'up' | 'down' |
  'crow' | 'crowIn' | 'feather' | 'knife' | 'star' | 'hand';

export interface Nudge {
  dx?: number;
  dz?: number;
  dy?: number;
  /** Lean, in radians. */
  tilt?: number;
  /** Height, 1 is as it is. */
  squash?: number;
  hidden?: boolean;
  /** Stands here instead of wherever it would be. */
  at?: { x: number; z: number };
}

export interface Draw {
  /** A flat picture turned to the camera. `add` lights up what is behind it; without it it covers. */
  sprite(kind: Sprite, x: number, y: number, z: number, size: number, color: string, alpha: number,
    turn?: number, add?: boolean): void;
  rock(x: number, y: number, z: number, size: number, spin: number): void;
  shard(x: number, y: number, z: number, size: number, spin: number, color: string, alpha: number): void;
  /** A soft ring spreading on the ground. */
  ring(x: number, z: number, radius: number, color: string, alpha: number, time: number, y?: number): void;
  /** A split in the ground, open as far as `progress` of the way. */
  crack(x0: number, z0: number, x1: number, z1: number, progress: number, color: string, alpha: number,
    time: number): void;
  /** A curved cut seen face on, swept as far as `progress`. */
  slash(x: number, y: number, z: number, turn: number, size: number, progress: number, color: string,
    alpha: number): void;
  dome(x: number, y: number, z: number, radius: number, color: string, alpha: number): void;
  /** A streak of light between two points, bright in the middle. */
  beam(ax: number, ay: number, az: number, bx: number, by: number, bz: number, width: number, color: string,
    alpha: number, over?: boolean): void;
  /** An arrow whose head is at the point, flying along the direction. */
  arrow(x: number, y: number, z: number, dx: number, dy: number, dz: number, length: number): void;
  /** A column of fire or light standing on the ground. */
  pillar(x: number, z: number, radius: number, height: number, color: string, alpha: number, time: number): void;
  /** A magic circle on the ground. */
  rune(x: number, z: number, radius: number, turn: number, color: string, alpha: number): void;
  /** A flat stain on the ground that does not shine. */
  stain(x: number, z: number, radius: number, color: string, alpha: number): void;
  /** A shape of a unit left behind where it passed. */
  ghost(x: number, y: number, z: number, color: string, alpha: number): void;
  /** A cell of the board lit up: along its edge, so that the ground still shows. */
  tile(cell: Cell, color: string, alpha: number): void;
  /** The warning on a cell that is about to be struck. */
  mark(cell: Cell, side: Side, alpha: number): void;
  /** The flash of a blow. */
  light(x: number, y: number, z: number, color: string, power: number): void;
  /** The steady light of something burning or shining, which falls on the ground and whoever is near. */
  shine(x: number, y: number, z: number, color: string, power: number): void;
  shake(amount: number): void;
  unit(id: number, nudge: Nudge): void;
}
