// Old stone: what its face looks like, worked out from noise, and blocks and slabs of it with worn edges.
// Many pieces go into one mesh, each a little different in shade and showing another part of the face.

import { RawTexture } from '@babylonjs/core/Materials/Textures/rawTexture';
import { Texture } from '@babylonjs/core/Materials/Textures/texture';
import { StandardMaterial } from '@babylonjs/core/Materials/standardMaterial';
import { Color3 } from '@babylonjs/core/Maths/math.color';
import { Mesh } from '@babylonjs/core/Meshes/mesh';
import { VertexData } from '@babylonjs/core/Meshes/mesh.vertexData';
import type { Scene } from '@babylonjs/core/scene';
import { border, hash, layered } from './noise';
import type { Theme } from './theme';

type Surface = Theme['surface'];

/** Pixels along a side of the face, and how many units of the board it covers. */
const SIZE = 512;
const SPAN = 5;

export interface Face {
  size: number;
  /** Red, green, blue and alpha of each pixel. */
  shade: Uint8Array;
  /** Which way each pixel leans. */
  lean: Uint8Array;
}

/** The face of a stone. `moss` is the moss's colour as three numbers of 0 to 1. */
export function face(surface: Pick<Surface, 'relief' | 'cracks' | 'moss'>, moss: number[], size = SIZE): Face {
  const height = new Float32Array(size * size);
  const tone = new Float32Array(size * size);
  const green = new Float32Array(size * size);
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const u = x / size;
      const v = y / size;
      const i = y * size + x;
      const rough = layered(u * 8, v * 8, 1, 8, 5);
      const broad = layered(u * 3, v * 3, 41, 3, 3);
      // Plates of broken ground, their borders bent, and open only here and there.
      const bend = layered(u * 6, v * 6, 71, 6, 4) - 0.5;
      const near = border(u * 5 + bend * 1.3, v * 5 + bend * 1.1, 11, 5);
      const open = Math.max(0, Math.min(1, (layered(u * 4, v * 4, 91, 4, 2) - 0.5 + (surface.cracks - 0.5) * 0.5) * 7));
      const split = Math.max(0, 1 - near / 0.045) * open;
      // Small pits where the face has flaked.
      const pit = Math.max(0, layered(u * 14, v * 14, 131, 14, 2) - 0.68) * 2.2;
      height[i] = rough * 0.9 + broad * 0.5 - split * 0.55 - pit * 0.5;
      tone[i] = Math.max(0, 0.42 + rough * 0.62 + (broad - 0.5) * 0.45 - split * 0.55 - pit * 0.35);
      green[i] = Math.max(0, Math.min(1, (layered(u * 5, v * 5, 171, 5, 4) - 0.56) * 7)) * surface.moss * (0.5 + rough);
    }
  }
  const shade = new Uint8Array(size * size * 4);
  const lean = new Uint8Array(size * size * 4);
  const step = surface.relief * (size / 512) * 5;
  const byte = (value: number) => Math.max(0, Math.min(255, Math.round(value * 255)));
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const i = y * size + x;
      const g = Math.min(1, green[i]);
      for (let c = 0; c < 3; c++) shade[i * 4 + c] = byte(tone[i] * (1 - g) + moss[c] * (0.35 + tone[i] * 0.7) * g);
      const across = (height[y * size + ((x + 1) % size)] - height[y * size + ((x + size - 1) % size)]) * step;
      const along = (height[((y + 1) % size) * size + x] - height[((y + size - 1) % size) * size + x]) * step;
      const long = Math.hypot(across, along, 1);
      lean[i * 4] = byte(0.5 - (0.5 * across) / long);
      lean[i * 4 + 1] = byte(0.5 - (0.5 * along) / long);
      lean[i * 4 + 2] = byte(0.5 + 0.5 / long);
      shade[i * 4 + 3] = lean[i * 4 + 3] = 255;
    }
  }
  return { size, shade, lean };
}

/** One material for all the stone there is; the shade of each piece is in its own corners. */
export function stoneMaterial(scene: Scene, surface: Surface, reach: number): StandardMaterial {
  const { size, shade, lean } = face(surface, Color3.FromHexString(surface.mossColor).asArray());
  const picture = (name: string, data: Uint8Array): RawTexture => {
    const texture = RawTexture.CreateRGBATexture(data, size, size, scene, true, false, Texture.TRILINEAR_SAMPLINGMODE);
    texture.name = name;
    texture.wrapU = texture.wrapV = Texture.WRAP_ADDRESSMODE;
    texture.anisotropicFilteringLevel = 8;
    return texture;
  };
  const material = new StandardMaterial('stone', scene);
  material.diffuseTexture = picture('stone', shade);
  material.bumpTexture = picture('stone-lean', lean);
  material.specularColor = Color3.White().scale(surface.gloss);
  material.specularPower = 28;
  material.maxSimultaneousLights = reach;
  return material;
}

/** Where a piece is put: moved, turned about the upright and tipped. */
export interface At {
  x: number;
  y: number;
  z: number;
  turn?: number;
  tip?: number;
}

type Point = [number, number, number];

/** Collects pieces of stone and makes one mesh of them. */
export class Mason {
  private readonly positions: number[] = [];
  private readonly indices: number[] = [];
  private readonly uvs: number[] = [];
  private readonly colors: number[] = [];
  private count = 0;

  constructor(private readonly wear: number) {}

  private roll(piece: number, i: number): number {
    return hash(piece, i, 7);
  }

  // A run of points as one smooth face; `skin` gives the place on the picture.
  private lay(points: Point[], skin: [number, number][], faces: number[], at: At, color: number[]): void {
    const base = this.positions.length / 3;
    const [ct, st, cp, sp] = [Math.cos(at.turn ?? 0), Math.sin(at.turn ?? 0), Math.cos(at.tip ?? 0), Math.sin(at.tip ?? 0)];
    for (const [x, y, z] of points) {
      const [ty, tz] = [y * cp - z * sp, y * sp + z * cp];
      this.positions.push(at.x + x * ct + tz * st, at.y + ty, at.z - x * st + tz * ct);
      this.colors.push(color[0], color[1], color[2], 1);
    }
    for (const [u, v] of skin) this.uvs.push(u / SPAN, v / SPAN);
    for (const i of faces) this.indices.push(base + i);
  }

  /**
   * A flat-topped piece with the outline given (going round one way), its edges chipped and worn away. Its top
   * is at `at.y` and never above it.
   */
  slab(outline: [number, number][], thick: number, at: At, hex: string, uneven = 1): void {
    const piece = this.count++;
    const roll = (i: number) => this.roll(piece, i);
    const shade = 1 + (roll(0) - 0.5) * 0.34 * uneven;
    const warm = 1 + (roll(1) - 0.5) * 0.08 * uneven;
    const { r, g, b } = Color3.FromHexString(hex);
    const color = [r * shade * warm, g * shade, (b * shade) / warm];
    const sink = roll(2) * 0.03 * uneven;
    const [leanX, leanZ] = [(roll(3) - 0.5) * 0.02 * uneven, (roll(4) - 0.5) * 0.02 * uneven];
    const turn = roll(5) * Math.PI * 2;
    const [u0, v0, cos, sin] = [roll(6) * SPAN, roll(7) * SPAN, Math.cos(turn), Math.sin(turn)];
    const on = (x: number, z: number): [number, number] => [u0 + x * cos - z * sin, v0 + x * sin + z * cos];
    const rim: Point[] = [];
    const edge: Point[] = [];
    const parts = 5;
    outline.forEach(([x, z], i) => {
      const [nx, nz] = outline[(i + 1) % outline.length];
      for (let k = 0; k < parts; k++) {
        const f = k / parts;
        const [px, pz] = [x + (nx - x) * f, z + (nz - z) * f];
        // Corners and odd spots are knocked off further than the rest.
        const chip = this.wear * ((k === 0 ? 0.05 : 0.012) + 0.06 * roll(20 + i * parts + k) ** 3);
        const long = Math.hypot(px, pz) || 1;
        const inner = 1 - (chip + 0.035) / long;
        const outer = 1 - (chip * 0.45) / long;
        rim.push([px * inner, Math.min(0, -sink + px * leanX + pz * leanZ), pz * inner]);
        edge.push([px * outer, -0.035 - sink - chip * 0.4, pz * outer]);
      }
    });
    const n = rim.length;
    const middle: Point = [0, Math.min(0, -sink), 0];
    const around = (make: (i: number, j: number) => number[]) => rim.flatMap((_, i) => make(i, (i + 1) % n));
    this.lay([middle, ...rim], [middle, ...rim].map(([x, , z]) => on(x, z)), around((i, j) => [0, 1 + i, 1 + j]), at, color);
    const wall = (top: Point[], low: Point[]) => this.lay([...top, ...low],
      [...top, ...low].map(([x, y, z]) => on(x * 1.05 + y * 0.6, z * 1.05 - y * 0.6)),
      around((i, j) => [i, n + i, j, j, n + i, n + j]), at, color);
    wall(rim, edge);
    wall(edge, edge.map(([x, , z]) => [x, -thick, z]));
  }

  block(wide: number, thick: number, deep: number, at: At, hex: string, uneven = 1): void {
    this.slab([[-wide / 2, -deep / 2], [wide / 2, -deep / 2], [wide / 2, deep / 2], [-wide / 2, deep / 2]],
      thick, at, hex, uneven);
  }

  /** A fluted shaft on a foot, broken off unevenly at the top. `at` is the middle of its foot. */
  column(tall: number, wide: number, at: At, hex: string): void {
    const piece = this.count++;
    const { r, g, b } = Color3.FromHexString(hex);
    const sides = 28;
    const rings = Math.max(3, Math.round(tall / 0.5));
    const points: Point[] = [];
    const skin: [number, number][] = [];
    for (let ring = 0; ring <= rings + 1; ring++) {
      for (let i = 0; i <= sides; i++) {
        const a = (i / sides) * Math.PI * 2;
        const jag = ring >= rings ? (this.roll(piece, (i % sides) >> 2) - 0.35) * 0.9 * this.wear : 0;
        const flute = 1 - 0.05 * Math.abs(Math.sin((i / sides) * Math.PI * 14));
        // Drums laid on one another, a little out of line.
        const drum = Math.floor((ring / rings) * 3);
        const off = (this.roll(piece, 90 + drum) - 0.5) * 0.05;
        const radius = ring > rings ? 0 : (wide / 2) * flute * (1.06 - 0.12 * (ring / rings));
        points.push([Math.cos(a) * radius + off, 0.3 + (Math.min(ring, rings) / rings) * tall + jag * (ring > rings ? 0.5 : 1),
          Math.sin(a) * radius + off]);
        skin.push([(i / sides) * wide * 3 + piece, ring * 0.5 + piece * 0.7]);
      }
    }
    const faces: number[] = [];
    for (let ring = 0; ring <= rings; ring++) {
      for (let i = 0; i < sides; i++) {
        const [p, q] = [ring * (sides + 1) + i, (ring + 1) * (sides + 1) + i];
        faces.push(p, p + 1, q, p + 1, q + 1, q);
      }
    }
    this.lay(points, skin, faces, at, [r, g, b]);
    this.block(wide * 1.45, 0.34, wide * 1.45, { ...at, y: at.y + 0.32 }, hex, 0.4);
  }

  /** Broken lumps lying in a heap. */
  rubble(spread: number, at: At, hex: string): void {
    const heap = this.count;
    for (let i = 0; i < 9; i++) {
      const roll = (k: number) => this.roll(heap * 31 + i, k);
      const size = (0.25 + 0.55 * roll(1) ** 2) * spread;
      const a = roll(2) * Math.PI * 2;
      const away = Math.sqrt(roll(3)) * spread * 1.5;
      const corners = 5 + Math.floor(roll(4) * 3);
      const outline = Array.from({ length: corners }, (_, k): [number, number] => {
        const angle = (k / corners) * Math.PI * 2;
        const radius = size * (0.4 + 0.25 * roll(10 + k));
        return [Math.cos(angle) * radius, Math.sin(angle) * radius];
      });
      this.slab(outline, size * 0.7, {
        x: at.x + Math.cos(a) * away, y: at.y + size * (0.45 + 0.3 * roll(5)), z: at.z + Math.sin(a) * away,
        turn: roll(6) * 6, tip: (roll(7) - 0.5) * 0.9,
      }, hex);
    }
  }

  build(name: string, scene: Scene, material: StandardMaterial): Mesh {
    const data = new VertexData();
    data.positions = this.positions;
    data.indices = this.indices;
    data.uvs = this.uvs;
    data.colors = this.colors;
    const normals: number[] = [];
    VertexData.ComputeNormals(this.positions, this.indices, normals);
    data.normals = normals;
    const mesh = new Mesh(name, scene);
    data.applyToMesh(mesh);
    mesh.material = material;
    mesh.receiveShadows = true;
    mesh.isPickable = false;
    return mesh;
  }
}
