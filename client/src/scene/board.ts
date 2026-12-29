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
import type { Scene } from '@babylonjs/core/scene';
import { boardExtent, cellPoint } from '../replay/hex';
import type { Board } from '../replay/types';
import type { Assets } from './assets';
import type { Paint } from './paint';
import type { Prop, Theme } from './theme';

export interface Built {
  root: TransformNode;
  /** The table and what stands on it, put away when the picture is small. */
  around: TransformNode;
  lights: PointLight[];
}

export function buildBoard(scene: Scene, paint: Paint, assets: Assets, theme: Theme, board: Board): Built {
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

  for (let row = 0; row < board.rows; row++) {
    for (let col = 0; col < board.cols; col++) {
      const at = cellPoint({ col, row }, board);
      const ours = row < board.playerRows;
      const odd = (col + row) % 2 === 1;
      const color = ours ? (odd ? theme.board.playerAlt : theme.board.player)
        : odd ? theme.board.enemyAlt : theme.board.enemy;
      const tile = place(
        CreateCylinder('cell', { height: 0.12, diameter: 1.88, tessellation: 6 }, scene), color, at.x, -0.06, at.z);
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

  for (const prop of theme.props) standProp(prop);

  const lights = theme.lights.flames.map((flame) => {
    const light = new PointLight('flame', new Vector3(flame.at[0], 2.4, flame.at[1]), scene);
    light.diffuse = Color3.FromHexString(flame.color);
    light.specular = Color3.Black();
    light.intensity = flame.intensity;
    light.range = flame.range;
    return light;
  });

  function standProp(prop: Prop): void {
    const at = new TransformNode(prop.kind, scene);
    at.position.set(prop.at[0], -0.3, prop.at[1]);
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

  return { root, around, lights };
}
