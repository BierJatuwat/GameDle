// Fire, smoke and mist as pictures worked out from noise, for what stands around the board and for effects.

import { Constants } from '@babylonjs/core/Engines/constants';
import { RawTexture } from '@babylonjs/core/Materials/Textures/rawTexture';
import { Texture } from '@babylonjs/core/Materials/Textures/texture';
import { StandardMaterial } from '@babylonjs/core/Materials/standardMaterial';
import { Color3 } from '@babylonjs/core/Maths/math.color';
import { CreatePlane } from '@babylonjs/core/Meshes/Builders/planeBuilder';
import type { Mesh } from '@babylonjs/core/Meshes/mesh';
import type { TransformNode } from '@babylonjs/core/Meshes/transformNode';
import type { Scene } from '@babylonjs/core/scene';
import { layered } from './noise';

/** How solid a picture is at a point, across and up, each 0 to 1. */
type Shape = (u: number, v: number) => number;

const clamp = (v: number): number => Math.max(0, Math.min(1, v));
const step = (from: number, to: number, v: number): number => {
  const k = clamp((v - from) / (to - from));
  return k * k * (3 - 2 * k);
};

export const SHAPES = {
  glow: (u, v) => step(1, 0, Math.hypot(u - 0.5, v - 0.5) * 2) ** 2,
  // A tongue of flame: broad low down, torn into points higher up.
  flame: (u, v) => {
    const bend = (layered(u * 3, v * 3, 5, 64, 3) - 0.5) * 0.7 * v;
    const x = Math.abs(u - 0.5 + bend) * 2;
    const wide = 0.62 * Math.sin(Math.PI * Math.min(1, 0.16 + v * 0.95)) ** 0.8 * (1 - v * 0.55);
    const tear = layered(u * 7, v * 3.2, 23, 64, 4);
    return step(0, 0.26, wide - x) * step(v * 0.8 - 0.12, v * 0.8 + 0.08, tear) * step(0, 0.08, v) * step(1, 0.86, v);
  },
  // Billows with torn edges and holes in them.
  smoke: (u, v) => {
    const r = Math.hypot(u - 0.5, v - 0.5) * 2;
    const billow = layered(u * 4, v * 4, 61, 64, 5);
    return step(0, 0.36, billow * 1.7 - 0.22 - r * 0.72) * step(1, 0.8, r) * (0.45 + 0.75 * step(0.3, 0.7, layered(u * 7, v * 7, 83, 64, 4)));
  },
  // Thin mist that can be laid side by side.
  mist: (u, v) => step(0.42, 0.78, layered(u * 4, v * 4, 101, 4, 5)),
} satisfies Record<string, Shape>;

/** A picture of a shape: white, and as solid as the shape says. */
export function hazePicture(scene: Scene, name: string, shape: Shape, size: number, tiled = false): RawTexture {
  const data = new Uint8Array(size * size * 4);
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const i = (y * size + x) * 4;
      data[i] = data[i + 1] = data[i + 2] = 255;
      data[i + 3] = Math.round(255 * clamp(shape((x + 0.5) / size, (y + 0.5) / size)));
    }
  }
  const texture = RawTexture.CreateRGBATexture(data, size, size, scene, true, false, Texture.TRILINEAR_SAMPLINGMODE);
  texture.name = name;
  texture.hasAlpha = true;
  texture.wrapU = texture.wrapV = tiled ? Texture.WRAP_ADDRESSMODE : Texture.CLAMP_ADDRESSMODE;
  return texture;
}

export class Haze {
  private readonly made = new Map<string, StandardMaterial>();

  constructor(private readonly scene: Scene) {}

  private material(kind: keyof typeof SHAPES, color: string, add: boolean, tiled = false): StandardMaterial {
    let material = this.made.get(kind);
    if (!material) {
      material = new StandardMaterial(`haze-${kind}`, this.scene);
      material.diffuseColor = material.specularColor = Color3.Black();
      material.emissiveColor = Color3.FromHexString(color);
      material.disableLighting = true;
      material.fogEnabled = false;
      material.disableDepthWrite = true;
      material.backFaceCulling = false;
      material.opacityTexture = hazePicture(this.scene, `haze-${kind}`, SHAPES[kind], tiled ? 256 : 128, tiled);
      material.alphaMode = add ? Constants.ALPHA_ADD : Constants.ALPHA_COMBINE;
      this.made.set(kind, material);
    }
    return material;
  }

  private plane(name: string, material: StandardMaterial, pitch: number): Mesh {
    const mesh = CreatePlane(name, { size: 1 }, this.scene);
    mesh.material = material;
    mesh.rotation.x = pitch;
    mesh.isPickable = false;
    return mesh;
  }

  flame(color: string, pitch: number): Mesh {
    return this.plane('flame', this.material('flame', color, true), pitch * 0.5);
  }

  glow(color: string, pitch: number): Mesh {
    return this.plane('glow', this.material('glow', color, true), pitch);
  }

  /** Mist in two layers over the ground; what is given back moves it to where it is at a moment. */
  lay(color: string, thick: number, ground: number, parent: TransformNode): (t: number) => void {
    const layers = [0.28, 0.62].map((height, i) => {
      const material = this.material('mist', color, false, true).clone(`haze-mist-${i}`);
      const texture = material.opacityTexture as RawTexture;
      texture.uScale = 3.2 - i;
      texture.vScale = 2.2 - i * 0.7;
      material.alpha = thick;
      const sheet = this.plane('mist', material, Math.PI / 2);
      sheet.scaling.set(46, 32, 1);
      sheet.position.y = ground + height;
      sheet.parent = parent;
      return { texture, way: i ? -1 : 1 };
    });
    return (t) => {
      for (const { texture, way } of layers) {
        texture.uOffset = (t / 90000) * way;
        texture.vOffset = t / 160000;
      }
    };
  }
}
