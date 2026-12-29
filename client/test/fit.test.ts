import { describe, expect, it } from 'vitest';
import { boardExtent, cellPoint } from '../src/replay/hex';
import { isCompact } from '../src/scene/detail';
import { fitDistance, framing, shapeOf, type Vec } from '../src/scene/fit';

const board = { cols: 7, rows: 8, playerRows: 4 };
const pitch = Math.PI / 4;
const fov = 0.6;

describe('the camera', () => {
  const extent = boardExtent(board);
  const cells: Vec[] = [];
  for (let row = 0; row < board.rows; row++) {
    for (let col = 0; col < board.cols; col++) {
      const at = cellPoint({ col, row }, board);
      cells.push([at.x, 0, at.z], [at.x, 2.2, at.z]);
    }
  }

  it.each([['16:9', 16 / 9], ['16:10', 16 / 10], ['4:3', 4 / 3], ['a phone held up', 9 / 19]])(
    'sees every cell and who stands on it at %s', (_, aspect) => {
      const points: Vec[] = [];
      for (const x of [-extent.x, extent.x]) {
        points.push([x, 0, -extent.z], [x, 0, extent.z], [x, 2.6, extent.z], [x, 2.2, -extent.z]);
      }
      const target: Vec = [0, 0.6, 0];
      const distance = fitDistance(points, target, pitch, fov, aspect);
      for (const [x, y, z] of cells) {
        // Into the camera's own axes.
        const fy = y - target[1];
        const depth = distance - fy * Math.sin(pitch) + (z - target[2]) * Math.cos(pitch);
        const up = fy * Math.cos(pitch) + (z - target[2]) * Math.sin(pitch);
        expect(depth).toBeGreaterThan(0);
        expect(Math.abs(x) / depth).toBeLessThan(Math.tan(fov / 2) * aspect);
        expect(Math.abs(up) / depth).toBeLessThan(Math.tan(fov / 2));
      }
    });
});

describe('the small picture', () => {
  it('frames every cell more tightly, in a window of the board\'s own shape', () => {
    const tight = framing(board, true);
    const shape = shapeOf(tight, pitch);
    expect(shape).toBeGreaterThan(0.5);
    expect(shape).toBeLessThan(1.1);
    const at = (points: Vec[], margin: number) => fitDistance(points, [0, 0.6, 0], pitch, fov, 1 / shape, margin);
    expect(at(tight, 0.01)).toBeLessThan(at(framing(board, false), 0.04));
  });

  it('goes by the size of the picture, not by which window it is in', () => {
    expect(isCompact(360, 270)).toBe(true);
    expect(isCompact(390, 800)).toBe(true);
    expect(isCompact(1280, 720)).toBe(false);
  });
});
