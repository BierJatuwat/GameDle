// Where a cell is on the board. Offset coordinates are odd-r: odd rows sit half a cell to the right.
// x runs to the right and z away from the player's side; a cell is 1 from its centre to a corner.

import type { Board, Cell } from './types';

export interface Point {
  x: number;
  z: number;
}

const WIDTH = Math.sqrt(3);

export function cellPoint(cell: Cell, board: Board): Point {
  return {
    x: WIDTH * (cell.col + 0.5 * (cell.row & 1)) - (WIDTH * (board.cols - 0.5)) / 2,
    z: 1.5 * cell.row - (1.5 * (board.rows - 1)) / 2,
  };
}

/** Half the width and half the depth of the board, to its outermost corners. */
export function boardExtent(board: Board): Point {
  return { x: (WIDTH * (board.cols + 0.5)) / 2, z: (1.5 * (board.rows - 1)) / 2 + 1 };
}

/** The turn about the upright axis that faces a model towards direction 0-5 of the rules. */
export function facingYaw(facing: number): number {
  const angle = (facing * Math.PI) / 3;
  return Math.atan2(Math.cos(angle), Math.sin(angle));
}

/** Steps between two cells. */
export function distance(a: Cell, b: Cell): number {
  const q = (cell: Cell) => cell.col - (cell.row - (cell.row & 1)) / 2;
  const dq = q(a) - q(b);
  const dr = a.row - b.row;
  return Math.max(Math.abs(dq), Math.abs(dr), Math.abs(dq + dr));
}

export function yawTowards(from: Point, to: Point): number {
  return Math.atan2(to.x - from.x, to.z - from.z);
}
