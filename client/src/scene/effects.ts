// Draws the effects under way, out of a fixed stock of shapes that are moved and coloured each frame.
// Nothing here is remembered between frames: the same moment always gives the same picture.

import { DynamicTexture } from '@babylonjs/core/Materials/Textures/dynamicTexture';
import { StandardMaterial } from '@babylonjs/core/Materials/standardMaterial';
import { Color3 } from '@babylonjs/core/Maths/math.color';
import { CreateDisc } from '@babylonjs/core/Meshes/Builders/discBuilder';
import { CreateSphere } from '@babylonjs/core/Meshes/Builders/sphereBuilder';
import { CreateTorus } from '@babylonjs/core/Meshes/Builders/torusBuilder';
import { Mesh } from '@babylonjs/core/Meshes/mesh';
import { VertexData } from '@babylonjs/core/Meshes/mesh.vertexData';
import type { Scene } from '@babylonjs/core/scene';
import type { Effect, EffectData } from '../replay/effects';
import { cellPoint, type Point } from '../replay/hex';
import type { Board, Side } from '../replay/types';
import type { Paint } from './paint';
import type { Theme } from './theme';

export interface EffectLooks extends EffectData {
  colors: Record<string, string>;
  neutral: string;
}

class Pool {
  private readonly made: Mesh[] = [];
  private used = 0;

  constructor(private readonly make: () => Mesh) {}

  take(): Mesh {
    if (this.used === this.made.length) {
      const mesh = this.make();
      mesh.isPickable = false;
      this.made.push(mesh);
    }
    const mesh = this.made[this.used++];
    mesh.setEnabled(true);
    mesh.scaling.setAll(1);
    mesh.rotation.setAll(0);
    mesh.visibility = 1;
    return mesh;
  }

  rest(): void {
    this.used = 0;
    for (const mesh of this.made) mesh.setEnabled(false);
  }
}

const clamp = (v: number): number => Math.max(0, Math.min(1, v));

export class EffectLayer {
  private readonly balls: Pool;
  private readonly rings: Pool;
  private readonly discs: Pool;
  private readonly arcs: Pool;
  private readonly marks: Record<Side, Pool>;

  constructor(
    scene: Scene, private readonly paint: Paint, theme: Theme, private readonly looks: EffectLooks,
    private readonly board: Board,
  ) {
    this.balls = new Pool(() => CreateSphere('spark', { diameter: 1, segments: 6 }, scene));
    this.rings = new Pool(() => CreateTorus('ripple', { diameter: 1, thickness: 0.07, tessellation: 24 }, scene));
    this.discs = new Pool(() => {
      const disc = CreateDisc('patch', { radius: 0.9, tessellation: 6 }, scene);
      disc.bakeCurrentTransformIntoVertices();
      return disc;
    });
    this.arcs = new Pool(() => arc(scene));
    const marks = (side: Side) => {
      const material = warning(scene, theme.warning[side], side);
      return new Pool(() => {
        const mark = CreateDisc('mark', { radius: 0.92, tessellation: 6 }, scene);
        mark.material = material;
        return mark;
      });
    };
    this.marks = { player: marks('player'), enemy: marks('enemy') };
  }

  /** `where` gives the spot a unit is at, at a time. */
  draw(effects: readonly Effect[], t: number, where: (id: number, at: number) => Point): void {
    for (const pool of [this.balls, this.rings, this.discs, this.arcs, this.marks.player, this.marks.enemy]) pool.rest();
    for (const effect of effects) this.one(effect, t, where);
  }

  private color(effect: Effect): string {
    const { colors, neutral } = this.looks;
    return effect.element && Object.hasOwn(colors, effect.element) ? colors[effect.element] : neutral;
  }

  private one(effect: Effect, t: number, where: (id: number, at: number) => Point): void {
    const color = this.color(effect);
    const material = this.paint.of(color, true);
    const from = where(effect.unitId, effect.impact);
    const cells = effect.cells.map((cell) => cellPoint(cell, this.board));
    const to = effect.targetId ? where(effect.targetId, effect.impact) : cells[0] ?? from;
    // 0 to 1 on the way to the moment, then 0 to 1 after it.
    const coming = clamp((t - effect.start) / Math.max(1, effect.impact - effect.start));
    const after = clamp((t - effect.impact) / Math.max(1, effect.end - effect.impact));
    const landed = t >= effect.impact;
    const yaw = Math.atan2(to.x - from.x, to.z - from.z);

    const ball = (x: number, y: number, z: number, size: number, visibility = 1) => {
      const mesh = this.balls.take();
      mesh.material = material;
      mesh.position.set(x, y, z);
      mesh.scaling.setAll(size);
      mesh.visibility = visibility;
    };
    const ring = (x: number, z: number, size: number, visibility: number, y = 0.12) => {
      const mesh = this.rings.take();
      mesh.material = material;
      mesh.position.set(x, y, z);
      mesh.scaling.set(size, 1, size);
      mesh.visibility = visibility;
    };
    const flight = (size: number, height: number) => {
      // A head and a short tail behind it.
      for (let i = 0; i < 4; i++) {
        const part = coming - i * 0.07;
        if (part < 0) continue;
        ball(from.x + (to.x - from.x) * part, 1.1 + Math.sin(Math.PI * part) * height,
          from.z + (to.z - from.z) * part, size * (1 - i * 0.2), 1 - i * 0.22);
      }
    };

    switch (effect.pattern) {
      case 'projectile':
        if (!landed) flight(0.26, 0.5);
        else ring(to.x, to.z, 0.5 + after, 1 - after, 0.9);
        break;
      case 'fireball':
        if (!landed) {
          flight(0.62, 1.1);
        } else {
          for (const cell of cells) {
            ball(cell.x, 0.45, cell.z, 1.1 + 0.5 * after, 0.75 * (1 - after));
            ring(cell.x, cell.z, 1 + after, 1 - after);
          }
          ball(to.x, 0.9, to.z, 1.2 + after * 2.4, 0.55 * (1 - after));
        }
        break;
      case 'burst':
        if (landed) {
          for (const cell of cells) {
            ring(cell.x, cell.z, 0.4 + 1.3 * after, 1 - after);
            ball(cell.x, 0.4 + after, cell.z, 0.5, 0.8 * (1 - after));
          }
        }
        break;
      case 'spray': {
        // Tongues going out from the hands to every cell.
        const gone = clamp((t - effect.start) / (effect.end - effect.start));
        for (const cell of cells) {
          for (let i = 0; i < 6; i++) {
            const part = gone * 1.6 - i * 0.12;
            if (part <= 0 || part > 1) continue;
            const wobble = Math.sin(i * 2.4 + cell.x) * 0.3;
            ball(from.x + (cell.x + wobble - from.x) * part, 1 - 0.5 * part, from.z + (cell.z - wobble - from.z) * part,
              0.18 + 0.45 * part, 0.95 - 0.5 * part);
          }
        }
        break;
      }
      case 'swing':
      case 'sweep': {
        const wide = effect.pattern === 'sweep';
        const mesh = this.arcs.take();
        mesh.material = material;
        mesh.position.set(from.x, 0.95, from.z);
        const part = clamp((t - effect.start) / (effect.end - effect.start));
        // It turns through the arc from one side to the other.
        mesh.rotation.y = yaw + (part - 0.5) * (wide ? 1.6 : 1);
        mesh.scaling.set(wide ? 2.3 : 1.25, 1, wide ? 2.3 : 1.25);
        mesh.visibility = Math.sin(Math.PI * clamp(part * 0.9 + 0.1)) * (wide ? 0.9 : 0.75);
        break;
      }
      case 'rise':
        for (let i = 0; i < 6; i++) {
          const part = clamp((t - effect.start) / (effect.end - effect.start) * 1.4 - i * 0.07);
          const cell = cells[0];
          ball(cell.x + Math.cos(i * 1.05) * 0.55, 0.2 + part * 1.8, cell.z + Math.sin(i * 1.05) * 0.55, 0.14,
            Math.sin(Math.PI * part));
        }
        break;
      case 'area':
        for (const cell of cells) {
          const disc = this.discs.take();
          disc.material = this.paint.of(color, true, 0.38);
          disc.position.set(cell.x, 0.02, cell.z);
          disc.rotation.set(Math.PI / 2, 0, Math.PI / 6);
          // Flickers with the time of the fight, so that it is the same at the same moment.
          for (let i = 0; i < 3; i++) {
            const phase = (t / 700 + i / 3 + cell.x * 0.17) % 1;
            ball(cell.x + Math.cos(i * 2.1 + cell.z) * 0.45, 0.1 + phase * 0.7, cell.z + Math.sin(i * 2.1) * 0.45,
              0.16 * (1 - phase) + 0.05, 1 - phase);
          }
        }
        break;
      case 'cells':
        for (const cell of cells) {
          const mark = this.marks[effect.side].take();
          mark.position.set(cell.x, 0.035, cell.z);
          mark.rotation.set(Math.PI / 2, 0, Math.PI / 6);
          // Fills as the cast comes, fades once it has landed.
          mark.visibility = landed ? 1 - after : 0.45 + 0.55 * coming;
        }
        break;
    }
  }
}

// A flat crescent in front of the unit, a third of a turn wide.
function arc(scene: Scene): Mesh {
  const positions: number[] = [];
  const indices: number[] = [];
  const steps = 14;
  for (let i = 0; i <= steps; i++) {
    const angle = (i / steps - 0.5) * 2.1;
    const thick = 0.28 * Math.sin((Math.PI * i) / steps) + 0.02;
    for (const radius of [0.8 - thick, 0.8]) positions.push(Math.sin(angle) * radius, 0, Math.cos(angle) * radius);
  }
  for (let i = 0; i < steps; i++) {
    const a = i * 2;
    indices.push(a, a + 1, a + 3, a, a + 3, a + 2, a, a + 3, a + 1, a, a + 2, a + 3);
  }
  const mesh = new Mesh('arc', scene);
  const data = new VertexData();
  data.positions = positions;
  data.indices = indices;
  data.applyToMesh(mesh);
  return mesh;
}

// The mark of a cell under threat. The sides differ in shape as well as colour: an enemy's is striped
// across like a warning sign, ours is ringed.
function warning(scene: Scene, color: string, side: Side): StandardMaterial {
  const size = 128;
  const texture = new DynamicTexture(`warning-${side}`, size, scene, true);
  const paint = texture.getContext() as unknown as CanvasRenderingContext2D;
  paint.clearRect(0, 0, size, size);
  paint.strokeStyle = color;
  paint.fillStyle = color;
  paint.globalAlpha = 0.28;
  paint.fillRect(0, 0, size, size);
  paint.globalAlpha = 1;
  if (side === 'enemy') {
    paint.lineWidth = 11;
    for (let x = -size; x < size * 2; x += 30) {
      paint.beginPath();
      paint.moveTo(x, 0);
      paint.lineTo(x + size, size);
      paint.stroke();
    }
  } else {
    paint.lineWidth = 8;
    for (const radius of [30, 50]) {
      paint.beginPath();
      paint.arc(size / 2, size / 2, radius, 0, 2 * Math.PI);
      paint.stroke();
    }
  }
  texture.update();
  texture.hasAlpha = true;
  const material = new StandardMaterial(`warning-${side}`, scene);
  material.emissiveTexture = texture;
  material.opacityTexture = texture;
  material.diffuseColor = Color3.Black();
  material.specularColor = Color3.Black();
  material.disableLighting = true;
  material.backFaceCulling = false;
  return material;
}
