// The board, the table under it and what stands around it. All of it comes from the theme.

import { CreateBox } from '@babylonjs/core/Meshes/Builders/boxBuilder';
import { CreateCylinder } from '@babylonjs/core/Meshes/Builders/cylinderBuilder';
import { CreateSphere } from '@babylonjs/core/Meshes/Builders/sphereBuilder';
import { CreateTorus } from '@babylonjs/core/Meshes/Builders/torusBuilder';
import { Color3 } from '@babylonjs/core/Maths/math.color';
import { PointLight } from '@babylonjs/core/Lights/pointLight';
import { Vector3 } from '@babylonjs/core/Maths/math.vector';
import { Mesh } from '@babylonjs/core/Meshes/mesh';
import { TransformNode } from '@babylonjs/core/Meshes/transformNode';
import type { AbstractMesh } from '@babylonjs/core/Meshes/abstractMesh';
import type { Scene } from '@babylonjs/core/scene';
import { boardExtent, cellPoint } from '../replay/hex';
import type { Board } from '../replay/types';
import type { Assets } from './assets';
import { Haze } from './haze';
import { waver } from './mood';
import { hash } from './noise';
import type { Paint } from './paint';
import { Mason, stoneMaterial } from './stone';
import type { Prop, Theme } from './theme';

export interface Built {
  root: TransformNode;
  /** The table and what stands on it, put away when the picture is small. */
  around: TransformNode;
  lights: PointLight[];
  /** What throws a shadow. */
  casters: AbstractMesh[];
  /** Moves the flames and the mist to where they are at a moment. */
  waver(t: number): void;
}

/** How far below the face of the board the ground is, unless the theme says. */
const DEPTH = 0.3;

/** `pitch` is how far down the camera looks, for what must face it. */
export function buildBoard(
  scene: Scene, paint: Paint, assets: Assets, theme: Theme, board: Board, pitch: number,
): Built {
  const root = new TransformNode('board', scene);
  const place = (mesh: Mesh, color: string, x: number, y: number, z: number): Mesh => {
    mesh.material = paint.of(color);
    mesh.position.set(x, y, z);
    mesh.parent = root;
    mesh.isPickable = false;
    return mesh;
  };
  const around = new TransformNode('around', scene);
  around.parent = root;
  const extent = boardExtent(board);
  const ground = -(theme.table?.depth ?? DEPTH);
  const casters: AbstractMesh[] = [];
  const flames: { mesh: Mesh; tall: number; seed: number }[] = [];
  const glows: { mesh: Mesh; power: number; seed: number }[] = [];
  const haze = new Haze(scene);
  const stone = theme.surface.kind === 'stone' ? stoneMaterial(scene, theme.surface, theme.lights.reach) : null;
  // What stands around is one piece of stonework, put away together with the rest.
  const pile = stone && new Mason(theme.surface.wear);

  if (stone) layStone();
  else layFlat();

  for (const prop of theme.props) standProp(prop);
  if (stone && pile) {
    const mesh = pile.build('stonework', scene, stone);
    mesh.parent = around;
    casters.push(mesh);
  }
  const mist = theme.fog.mist > 0 ? haze.lay(theme.fog.mistColor, theme.fog.mist, ground, around) : null;

  const lights = theme.lights.flames.map((flame) => {
    const light = new PointLight('flame', new Vector3(flame.at[0], 2.4, flame.at[1]), scene);
    light.diffuse = Color3.FromHexString(flame.color);
    light.specular = Color3.Black();
    light.intensity = flame.intensity;
    light.range = flame.range;
    return light;
  });

  function cellColor(col: number, row: number): string {
    const odd = (col + row) % 2 === 1;
    if (row < board.playerRows) return odd ? theme.board.playerAlt : theme.board.player;
    return odd ? theme.board.enemyAlt : theme.board.enemy;
  }

  // A platform of worn tiles, walled with blocks down to the ground, which is laid with great flags.
  function layStone(): void {
    const tiles = new Mason(theme.surface.wear);
    for (let row = 0; row < board.rows; row++) {
      for (let col = 0; col < board.cols; col++) {
        const at = cellPoint({ col, row }, board);
        const corners = Array.from({ length: 6 }, (_, i): [number, number] => {
          const a = Math.PI / 6 + (i / 6) * Math.PI * 2;
          return [Math.cos(a) * 0.925, Math.sin(a) * 0.925];
        });
        tiles.slab(corners, 0.2, { x: at.x, y: 0, z: at.z }, cellColor(col, row));
      }
    }
    const [wide, deep] = [extent.x + 0.42, extent.z + 0.42];
    const courses = Math.max(1, Math.round(-ground / 0.55));
    const tall = -ground / courses;
    // Four walls of blocks, each course set back from the one below it and its joints out of step.
    for (let course = 0; course < courses; course++) {
      const out = course * 0.22;
      const walls: [number, number, number, number][] = [
        [0, deep + out, wide + out + 0.3, 0], [0, -deep - out, wide + out + 0.3, 0],
        [wide + out, 0, deep + out - 0.3, Math.PI / 2], [-wide - out, 0, deep + out - 0.3, Math.PI / 2],
      ];
      walls.forEach(([x, z, half, turn], wall) => {
        let from = -half;
        for (let i = 0; from < half - 0.05; i++) {
          let long = 1.1 + 0.8 * hash(i, course * 4 + wall, 3) - (i === 0 && course % 2 ? 0.5 : 0);
          if (half - from - long < 0.6) long = half - from;
          const middle = from + long / 2;
          tiles.block(long - 0.03, tall, 0.62, {
            x: x + middle * Math.cos(turn), y: 0.02 - course * tall, z: z - middle * Math.sin(turn), turn,
          }, theme.board.rim, 0.8);
          from += long;
        }
      });
    }
    // What shows between the tiles and where the rows fall short of the edge.
    tiles.block(wide * 2, 0.1, deep * 2, { x: 0, y: -0.09, z: 0 }, theme.board.line, 0);
    const top = tiles.build('cells', scene, stone!);
    top.parent = root;
    casters.push(top);
    if (theme.table) {
      const flags = new Mason(theme.surface.wear);
      const side = 2.6;
      for (let row = -5; row <= 9; row++) {
        for (let col = -8; col <= 8; col++) {
          const [x, z] = [(col + (row & 1) * 0.5) * side, row * side];
          if (Math.abs(x) < wide - side && Math.abs(z) < deep - side) continue;
          flags.block(side - 0.04, 0.3, side - 0.04, { x, y: ground, z }, theme.table.color);
        }
      }
      flags.build('ground', scene, stone!).parent = around;
      place(CreateBox('earth', { width: 50, height: 0.1, depth: 44 }, scene), theme.table.groove, 0, ground - 0.3, 6)
        .parent = around;
    }
  }

  function layFlat(): void {
    for (let row = 0; row < board.rows; row++) {
      for (let col = 0; col < board.cols; col++) {
        const at = cellPoint({ col, row }, board);
        const tile = place(
          CreateCylinder('cell', { height: 0.12, diameter: 1.88, tessellation: 6 }, scene), cellColor(col, row), at.x, -0.06, at.z);
        tile.rotation.y = Math.PI / 6;
      }
  }

  place(CreateBox('bed', { width: extent.x * 2 + 0.3, height: 0.2, depth: extent.z * 2 + 0.3 }, scene),
    theme.board.line, 0, -0.2, 0);
  for (const side of [-1, 1]) {
    place(CreateBox('rim', { width: extent.x * 2 + 1, height: 0.4, depth: 0.4 }, scene),
      theme.board.rim, 0, -0.1, side * (extent.z + 0.3));
    place(CreateBox('rim', { width: 0.4, height: 0.4, depth: extent.z * 2 + 1 }, scene),
      theme.board.rim, side * (extent.x + 0.3), -0.1, 0);
  }

  if (theme.table) {
    const table = CreateBox('table', { width: 44, height: 0.6, depth: 30 }, scene);
    place(table, theme.table.color, 0, -0.6, 0).parent = around;
    for (let z = -13.5; z <= 14; z += 3) {
      const groove = CreateBox('groove', { width: 44, height: 0.02, depth: 0.08 }, scene);
      place(groove, theme.table.groove, 0, -0.29, z).parent = around;
    }
  }
  }

  // Candles of the group, by how far each stands from the middle, its height and its width.
  function candles(at: TransformNode, prop: Prop, seed: number): void {
    const group = [[0, 0, 1.5, 0.42], [0.55, 0.18, 0.85, 0.36], [-0.3, 0.45, 0.55, 0.34], [0.2, -0.5, 0.4, 0.3], [-0.55, -0.2, 1.05, 0.32]];
    group.forEach(([x, z, tall, wide], i) => {
      const put = (mesh: Mesh, color: string, y: number, glow = false): Mesh => {
        mesh.material = paint.of(color, glow);
        mesh.parent = at;
        mesh.position.set(x, y, z);
        mesh.isPickable = false;
        return mesh;
      };
      // Wax that has run down and set around the foot.
      casters.push(put(CreateCylinder('wax', { height: tall, diameterTop: wide * 0.82, diameterBottom: wide, tessellation: 12 }, scene), prop.color!, tall / 2));
      put(CreateCylinder('pool', { height: 0.07, diameterTop: wide * 1.25, diameterBottom: wide * 1.9, tessellation: 11 }, scene), prop.color!, 0.035);
      for (let run = 0; run < 3; run++) {
        const a = hash(run, i, 5) * 7;
        const long = tall * (0.25 + 0.45 * hash(run, i, 6));
        const drop = put(CreateSphere('run', { diameter: 0.11, segments: 5 }, scene), prop.color!, tall - long / 2);
        drop.position.x += Math.cos(a) * wide * 0.44;
        drop.position.z += Math.sin(a) * wide * 0.44;
        drop.scaling.y = long / 0.11;
      }
      const flame = haze.flame(prop.flame!, pitch);
      flame.parent = at;
      flame.position.set(x, tall + 0.36, z);
      flames.push({ mesh: flame, tall: 0.8, seed: seed * 5 + i });
    });
    const glow = haze.glow(prop.flame!, pitch);
    glow.parent = at;
    glow.position.set(0, 1.5, 0);
    glow.scaling.setAll(4.2);
    glows.push({ mesh: glow, power: prop.glow!, seed });
  }

  function standProp(prop: Prop): void {
    const shade = prop.color!;
    if (pile && prop.kind === 'column') {
      return pile.column(prop.height ?? 3, prop.scale, { x: prop.at[0], y: ground, z: prop.at[1], turn: prop.turn }, shade);
    }
    if (pile && prop.kind === 'rubble') {
      return pile.rubble(prop.scale, { x: prop.at[0], y: ground, z: prop.at[1], turn: prop.turn }, shade);
    }
    const at = new TransformNode(prop.kind, scene);
    at.position.set(prop.at[0], ground, prop.at[1]);
    at.rotation.y = prop.turn ?? 0;
    at.scaling.setAll(prop.scale);
    at.parent = around;
    const part = (mesh: Mesh, color: string, y: number, glow = false): Mesh => {
      mesh.material = paint.of(color, glow);
      mesh.position.y = y;
      mesh.parent = at;
      return mesh;
    };
    if (prop.kind === 'model' && prop.model) {
      for (const node of assets.copy(prop.model).rootNodes) node.parent = at;
    } else if (prop.kind === 'candle' && prop.glow) {
      candles(at, prop, glows.length);
    } else if (prop.kind === 'candle') {
      part(CreateCylinder('wax', { height: 1.6, diameter: 0.5 }, scene), prop.color!, 0.8);
      const flame = part(CreateSphere('flame', { diameter: 0.26, segments: 8 }, scene), prop.flame!, 1.82, true);
      flame.scaling.y = 1.8;
    } else if (prop.kind === 'coins') {
      [[0, 0, 4], [0.55, 0.2, 2], [0.1, 0.6, 1]].forEach(([x, z, count]) => {
        for (let i = 0; i < count; i++) {
          const coin = part(CreateCylinder('coin', { height: 0.1, diameter: 0.5 }, scene), prop.color!, 0.06 + i * 0.11);
          coin.position.x = x + (i % 2) * 0.03;
          coin.position.z = z;
        }
      });
    } else if (prop.kind === 'scroll') {
      const roll = part(CreateCylinder('paper', { height: 2.2, diameter: 0.45 }, scene), prop.color!, 0.23);
      roll.rotation.z = Math.PI / 2;
      const ribbon = part(CreateTorus('ribbon', { diameter: 0.46, thickness: 0.09 }, scene), prop.ribbon!, 0.23);
      ribbon.rotation.z = Math.PI / 2;
    }
  }

  return {
    root, around, lights, casters,
    waver(t) {
      for (const { mesh, tall, seed } of flames) {
        mesh.scaling.set(tall * 0.62 * waver(t + 50, seed, 0.12), tall * waver(t, seed, 0.2), 1);
        mesh.rotation.z = 0.12 * (waver(t, seed + 9, 1) - 1);
      }
      for (const { mesh, power, seed } of glows) mesh.visibility = power * waver(t, seed, 0.12);
      mist?.(t);
    },
  };
}
