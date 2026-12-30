// The shapes an enemy may be drawn as. Which enemy takes which, and what the pages say of it, come from
// /api/looks (looks.js): nothing here names a thing of the game.

/** The corners of a shape, around its middle and about 1 from it. */
export const SHAPES = {
  square: [[-1, -1], [1, -1], [1, 1], [-1, 1]].map(([a, b]) => [a * 0.8, b * 0.8]),
  triangle: [[0, -1.15], [1.1, 0.85], [-1.1, 0.85]],
  diamond: [[0, -1.2], [1.05, 0], [0, 1.2], [-1.05, 0]],
  shield: [[-1, -0.95], [1, -0.95], [1, 0.25], [0, 1.2], [-1, 0.25]],
  cross: [[-0.45, -1.15], [0.45, -1.15], [0.45, -0.45], [1.15, -0.45], [1.15, 0.45], [0.45, 0.45],
    [0.45, 1.15], [-0.45, 1.15], [-0.45, 0.45], [-1.15, 0.45], [-1.15, -0.45], [-0.45, -0.45]],
  dagger: [[-1.1, -0.85], [1.1, -0.85], [0, 1.15]],
  hex: [0, 1, 2, 3, 4, 5].map((i) => [Math.cos((Math.PI / 180) * (60 * i - 30)), Math.sin((Math.PI / 180) * (60 * i - 30))]),
};

export function enemyPath(ctx, shape, x, y, r) {
  ctx.beginPath();
  for (const [a, b] of SHAPES[shape] ?? SHAPES.square) ctx.lineTo(x + a * r, y + b * r);
  ctx.closePath();
}
