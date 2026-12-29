// What the packs do not have, built from simple shapes. The weapons here and the pawn are stand-ins.
// Weapons are in the space of a hand slot: the grip at the origin, the business end towards +y.

import { CreateBox } from '@babylonjs/core/Meshes/Builders/boxBuilder';
import { CreateCylinder } from '@babylonjs/core/Meshes/Builders/cylinderBuilder';
import { CreateSphere } from '@babylonjs/core/Meshes/Builders/sphereBuilder';
import { CreateTorus } from '@babylonjs/core/Meshes/Builders/torusBuilder';
import { Vector3 } from '@babylonjs/core/Maths/math.vector';
import { Mesh } from '@babylonjs/core/Meshes/mesh';
import { TransformNode } from '@babylonjs/core/Meshes/transformNode';
import type { Scene } from '@babylonjs/core/scene';
import type { Paint } from './paint';

// Colours of the things themselves, the same in every theme.
const WOOD = [0.45, 0.28, 0.14];
const METAL = [0.72, 0.74, 0.78];
const BRASS = [0.82, 0.66, 0.28];
const STRING = [0.92, 0.9, 0.82];
const hex = (rgb: number[]): string =>
  '#' + rgb.map((v) => Math.round(v * 255).toString(16).padStart(2, '0')).join('');

function rod(scene: Scene, parent: TransformNode, from: number, to: number, width: number, mesh?: Mesh): Mesh {
  const made = mesh ?? CreateCylinder('rod', { height: to - from, diameter: width, tessellation: 8 }, scene);
  made.position.y = (from + to) / 2;
  made.parent = parent;
  return made;
}

export function weaponShape(
  shape: 'bow' | 'spear' | 'hammer' | 'scepter', scene: Scene, paint: Paint,
): TransformNode {
  const root = new TransformNode(shape, scene);
  const give = (mesh: Mesh, rgb: number[]): Mesh => {
    mesh.material = paint.thing(hex(rgb));
    mesh.parent ??= root;
    return mesh;
  };
  if (shape === 'bow') {
    // Two limbs curving away from the grip, and the string between their tips.
    const points = Array.from({ length: 13 }, (_, i) => {
      const a = (i / 12 - 0.5) * 2;
      return new Vector3(0, a * 0.95, 0.42 * (1 - a * a) - 0.1);
    });
    for (let i = 1; i < points.length; i++) {
      const limb = points[i].subtract(points[i - 1]);
      const piece = CreateBox('limb', { width: 0.07, height: limb.length() + 0.02, depth: 0.09 }, scene);
      piece.position = points[i].add(points[i - 1]).scale(0.5);
      piece.rotation.x = Math.atan2(limb.z, limb.y);
      give(piece, WOOD);
    }
    const string = CreateBox('string', { width: 0.015, height: 1.9, depth: 0.015 }, scene);
    string.position.z = -0.1;
    give(string, STRING);
  } else if (shape === 'spear') {
    give(rod(scene, root, -0.7, 1.7, 0.09), WOOD);
    const head = CreateCylinder('head', { height: 0.45, diameterTop: 0, diameterBottom: 0.24, tessellation: 4 }, scene);
    give(rod(scene, root, 1.7, 2.15, 0, head), METAL);
  } else if (shape === 'hammer') {
    give(rod(scene, root, -0.35, 1.0, 0.11), WOOD);
    const head = CreateBox('head', { width: 0.62, height: 0.34, depth: 0.34 }, scene);
    head.position.y = 1.12;
    give(head, METAL);
  } else {
    give(rod(scene, root, -0.3, 1.05, 0.08), BRASS);
    const orb = CreateSphere('orb', { diameter: 0.3, segments: 8 }, scene);
    orb.position.y = 1.22;
    give(orb, BRASS);
    const ring = CreateTorus('ring', { diameter: 0.34, thickness: 0.05, tessellation: 16 }, scene);
    ring.position.y = 1.05;
    give(ring, BRASS);
  }
  return root;
}

/** A plain wooden game piece, for whatever has no model. */
export function pawn(scene: Scene, paint: Paint, color: string): TransformNode {
  const root = new TransformNode('pawn', scene);
  const parts: [Mesh, number][] = [
    [CreateCylinder('foot', { height: 0.18, diameter: 0.9, tessellation: 20 }, scene), 0.09],
    [CreateCylinder('body', { height: 0.9, diameterBottom: 0.66, diameterTop: 0.22, tessellation: 20 }, scene), 0.6],
    [CreateSphere('head', { diameter: 0.46, segments: 10 }, scene), 1.2],
  ];
  for (const [mesh, y] of parts) {
    mesh.position.y = y;
    mesh.material = paint.of(color);
    mesh.parent = root;
  }
  return root;
}
