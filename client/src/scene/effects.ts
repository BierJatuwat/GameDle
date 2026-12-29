// Draws what the plan asks for, out of stocks of shapes that are moved and coloured each frame. Nothing
// is remembered between frames, and nothing new is made once a stock has grown as large as it needs to.

import { DynamicTexture } from '@babylonjs/core/Materials/Textures/dynamicTexture';
import type { BaseTexture } from '@babylonjs/core/Materials/Textures/baseTexture';
import { StandardMaterial } from '@babylonjs/core/Materials/standardMaterial';
import { ShaderMaterial } from '@babylonjs/core/Materials/shaderMaterial';
import { Constants } from '@babylonjs/core/Engines/constants';
import { Light } from '@babylonjs/core/Lights/light';
import { PointLight } from '@babylonjs/core/Lights/pointLight';
import { Color3 } from '@babylonjs/core/Maths/math.color';
import { Quaternion, Vector3 } from '@babylonjs/core/Maths/math.vector';
import { CreateCapsule } from '@babylonjs/core/Meshes/Builders/capsuleBuilder';
import { CreateCylinder } from '@babylonjs/core/Meshes/Builders/cylinderBuilder';
import { CreateDisc } from '@babylonjs/core/Meshes/Builders/discBuilder';
import { CreatePlane } from '@babylonjs/core/Meshes/Builders/planeBuilder';
import { CreatePolyhedron } from '@babylonjs/core/Meshes/Builders/polyhedronBuilder';
import { CreateSphere } from '@babylonjs/core/Meshes/Builders/sphereBuilder';
import { Mesh } from '@babylonjs/core/Meshes/mesh';
import '@babylonjs/core/Rendering/renderingGroup';
import type { Scene } from '@babylonjs/core/scene';
import type { Draw, Nudge, Sprite } from '../replay/kit/draw';
import type { Tints } from '../replay/kit/pieces';
import { cellPoint } from '../replay/hex';
import type { Board, Cell, Side } from '../replay/types';
import type { Paint } from './paint';
import { hazePicture, SHAPES } from './haze';
import type { Quality } from './mood';
import { shader, type ShaderKind } from './shaders';
import type { Theme } from './theme';

export interface EffectLooks {
  colors: Record<string, string>;
  neutral: string;
}

class Pool {
  private readonly made: Mesh[] = [];
  private used = 0;

  constructor(private readonly make: (n: number) => Mesh) {}

  take(): Mesh {
    if (this.used === this.made.length) {
      const mesh = this.make(this.made.length);
      mesh.isPickable = false;
      // Effects come and go every frame; working out what is in view for each would cost more than drawing it.
      mesh.alwaysSelectAsActiveMesh = true;
      this.made.push(mesh);
    }
    const mesh = this.made[this.used++];
    mesh.setEnabled(true);
    return mesh;
  }

  rest(): void {
    this.used = 0;
    for (const mesh of this.made) mesh.setEnabled(false);
  }
}

const FLAT = Math.PI / 2;
/** How many places skills light at once: the brightest of those asked for. */
const LAMPS = 3;
/** One in how many specks and billows is left out where the machine is to be spared; 0 for none. */
const SPARED: Record<Quality, { specks: number; billows: number }> = {
  high: { specks: 0, billows: 0 }, medium: { specks: 3, billows: 4 }, low: { specks: 2, billows: 2 },
};
/** Fainter than this nobody sees it. */
const UNSEEN = 0.02;
type Picture = Sprite | 'rune' | 'cell';

export class EffectLayer implements Draw {
  /** Shaking asked for in the last frame, and what each unit is to be moved by. */
  shaking = 0;
  readonly nudges = new Map<number, Nudge>();

  private readonly pools: Pool[] = [];
  private readonly colors = new Map<string, Color3>();
  private readonly sprites = new Map<string, StandardMaterial>();
  private readonly textures = new Map<Picture, BaseTexture>();
  private readonly planes: Pool;
  private readonly rocks: Pool;
  private readonly shards: Pool;
  private readonly arrows: Pool;
  private readonly ghosts: Pool;
  private readonly tiles: Pool;
  private readonly marks: Record<Side, Pool>;
  private readonly surfaces: Record<ShaderKind, Pool>;
  private readonly lamps: PointLight[];
  private facing = 0;
  private eye = Vector3.Zero();
  private calm = false;
  private linear = false;
  private spared = SPARED.high;
  private specks = 0;
  private billows = 0;

  constructor(
    private readonly scene: Scene, private readonly paint: Paint, private readonly theme: Theme, private readonly board: Board,
    private readonly tints: Tints,
  ) {
    const pool = (make: (n: number) => Mesh): Pool => {
      const made = new Pool(make);
      this.pools.push(made);
      return made;
    };
    const plane = () => CreatePlane('fx', { size: 1 }, scene);
    this.planes = pool(plane);
    this.rocks = pool((n) => {
      const rock = CreatePolyhedron('rock', { type: 2, size: 1 }, scene);
      rock.material = this.paint.of(n % 3 ? this.tints.rock : this.tints.rockLight);
      return rock;
    });
    this.shards = pool(() => CreatePolyhedron('shard', { type: 1, sizeX: 0.35, sizeY: 1, sizeZ: 0.35 }, scene));
    this.arrows = pool(() => this.arrowMesh());
    this.ghosts = pool(() => CreateCapsule('ghost', { radius: 0.33, height: 1.45, tessellation: 10 }, scene));
    this.tiles = pool(() => CreateDisc('lit', { radius: 0.93, tessellation: 6 }, scene));
    const marks = (side: Side) => {
      const material = warning(scene, theme.warning[side], side);
      return pool(() => {
        const mark = CreateDisc('mark', { radius: 0.92, tessellation: 6 }, scene);
        mark.material = material;
        return mark;
      });
    };
    this.marks = { player: marks('player'), enemy: marks('enemy') };

    const surface = (kind: ShaderKind, make: () => Mesh): Pool => pool((n) => {
      const mesh = make();
      // Each needs a material of its own, for its colour and strength are its own.
      mesh.material = shader(kind, `${kind}-${n}`, scene);
      return mesh;
    });
    const slashes = surface('slash', plane);
    this.surfaces = {
      ring: surface('ring', plane),
      crack: surface('crack', plane),
      beam: surface('beam', plane),
      slash: slashes,
      pillar: surface('pillar', () =>
        CreateCylinder('pillar', { height: 1, diameter: 2, tessellation: 24, cap: Mesh.NO_CAP }, scene)),
      dome: surface('dome', () => CreateSphere('dome', { diameter: 2, segments: 20 }, scene)),
    };
    this.lamps = Array.from({ length: LAMPS }, () => {
      const lamp = new PointLight('flash', new Vector3(0, 2, 0), scene);
      lamp.specular = Color3.Black();
      lamp.range = 8;
      lamp.intensity = 0;
      // The same on the ground and on those who stand on it.
      lamp.falloffType = Light.FALLOFF_STANDARD;
      return lamp;
    });
  }

  /** Puts everything away before a frame is drawn. `eye` is where the camera is and `pitch` how it tips. */
  begin(eye: Vector3, pitch: number, calm: boolean, linear: boolean, quality: Quality): void {
    this.linear = linear;
    this.spared = SPARED[quality];
    // Counted afresh for each picture, so that the same moment always leaves out the same ones.
    this.specks = this.billows = 0;
    for (const pool of this.pools) pool.rest();
    this.nudges.clear();
    this.shaking = 0;
    for (const lamp of this.lamps) lamp.intensity = 0;
    this.eye = eye;
    this.facing = pitch;
    this.calm = calm;
  }

  private color(hex: string): Color3 {
    let color = this.colors.get(hex);
    if (!color) this.colors.set(hex, (color = Color3.FromHexString(hex)));
    return color;
  }

  private texture(kind: Picture): BaseTexture {
    let texture = this.textures.get(kind);
    if (!texture) {
      if (kind === 'smoke' || kind === 'flame') {
        texture = hazePicture(this.scene, `fx-${kind}`, SHAPES[kind], 128);
      } else {
        const drawn = new DynamicTexture(`fx-${kind}`, kind === 'rune' ? 256 : 128, this.scene, true);
        const brush = drawn.getContext() as unknown as CanvasRenderingContext2D;
        if (kind === 'rune') brush.scale(2, 2);
        picture(brush, kind);
        drawn.update();
        texture = drawn;
      }
      texture.hasAlpha = true;
      this.textures.set(kind, texture);
    }
    return texture;
  }

  private flat(kind: Picture, hex: string, add: boolean): StandardMaterial {
    const key = `${kind}|${hex}|${add}`;
    let material = this.sprites.get(key);
    if (!material) {
      material = new StandardMaterial(key, this.scene);
      material.emissiveColor = this.color(hex);
      material.diffuseColor = Color3.Black();
      material.specularColor = Color3.Black();
      material.disableLighting = true;
      material.opacityTexture = this.texture(kind);
      material.backFaceCulling = false;
      material.disableDepthWrite = true;
      material.fogEnabled = false;
      material.alphaMode = add ? Constants.ALPHA_ADD : Constants.ALPHA_COMBINE;
      this.sprites.set(key, material);
    }
    return material;
  }

  private show(
    pool: Pool, x: number, y: number, z: number, alpha: number,
  ): Mesh | null {
    if (alpha <= 0.004) return null;
    const mesh = pool.take();
    mesh.position.set(x, y, z);
    mesh.visibility = Math.min(1, alpha);
    mesh.renderingGroupId = 0;
    return mesh;
  }

  sprite(
    kind: Sprite, x: number, y: number, z: number, size: number, color: string, alpha: number, turn = 0,
    add = true,
  ): void {
    if (alpha < UNSEEN) return;
    if (kind === 'smoke') {
      if (this.spared.billows && ++this.billows % this.spared.billows === 0) return;
    } else if (size < 0.25 && this.spared.specks && ++this.specks % this.spared.specks === 0) return;
    // Great soft glows are what dazzles most: turned down for those who ask for calm.
    const mesh = this.show(this.planes, x, y, z, this.calm && add && size > 1.4 ? alpha * 0.4 : alpha);
    if (!mesh) return;
    mesh.material = this.flat(kind, color, add);
    mesh.scaling.set(size, size, 1);
    mesh.rotationQuaternion = null;
    mesh.rotation.set(this.facing, 0, turn);
  }

  rock(x: number, y: number, z: number, size: number, spin: number): void {
    const mesh = size > 0.005 ? this.show(this.rocks, x, y, z, 1) : null;
    mesh?.scaling.setAll(size);
    mesh?.rotation.set(spin, spin * 0.7, 0);
  }

  shard(x: number, y: number, z: number, size: number, spin: number, color: string, alpha: number): void {
    const mesh = this.show(this.shards, x, y, z, alpha);
    if (!mesh) return;
    mesh.material = this.paint.of(color, true, 0.85);
    mesh.scaling.setAll(size);
    mesh.rotation.set(spin, spin * 0.5, spin * 0.7);
  }

  private surface(
    kind: ShaderKind, x: number, y: number, z: number, color: string, alpha: number, progress: number, time: number,
  ): Mesh | null {
    const mesh = this.show(this.surfaces[kind], x, y, z, alpha);
    if (!mesh) return null;
    const material = mesh.material as ShaderMaterial;
    material.setColor3('c', this.color(color));
    material.setFloat('a', Math.min(1.2, alpha));
    material.setFloat('p', progress);
    material.setFloat('l', this.linear ? 1 : 0);
    material.setFloat('t', time);
    material.setVector3('eye', this.eye);
    return mesh;
  }

  ring(x: number, z: number, radius: number, color: string, alpha: number, time: number, y = 0.06): void {
    const mesh = this.surface('ring', x, y, z, color, alpha, 0, time);
    mesh?.scaling.set(radius * 2, radius * 2, 1);
    mesh?.rotation.set(FLAT, 0, 0);
  }

  crack(
    x0: number, z0: number, x1: number, z1: number, progress: number, color: string, alpha: number, time: number,
  ): void {
    // From just ahead of the one who strikes to a little past the far end.
    const long = Math.hypot(x1 - x0, z1 - z0) + 0.4;
    const mesh = this.surface('crack', (x0 + x1) / 2, 0.035, (z0 + z1) / 2, color, alpha, progress, time);
    mesh?.scaling.set(long, 2.7, 1);
    mesh?.rotation.set(FLAT, Math.atan2(-(z1 - z0), x1 - x0), 0);
  }

  slash(x: number, y: number, z: number, turn: number, size: number, progress: number, color: string, alpha: number): void {
    const mesh = this.surface('slash', x, y, z, color, alpha, progress, 0);
    if (!mesh) return;
    mesh.scaling.set(size, size, 1);
    mesh.rotation.set(this.facing, 0, turn);
    // Over the units, so that the cut is never hidden inside the one it cuts.
    mesh.renderingGroupId = 1;
  }

  dome(x: number, y: number, z: number, radius: number, color: string, alpha: number): void {
    const mesh = this.surface('dome', x, y, z, color, alpha, 0, 0);
    mesh?.scaling.setAll(radius);
  }

  beam(
    ax: number, ay: number, az: number, bx: number, by: number, bz: number, width: number, color: string,
    alpha: number, over = false,
  ): void {
    const along = new Vector3(bx - ax, by - ay, bz - az);
    const long = along.length();
    if (long < 0.01 || width < 0.005) return;
    const mesh = this.surface('beam', (ax + bx) / 2, (ay + by) / 2, (az + bz) / 2, color, alpha, 0, 0);
    if (!mesh) return;
    // Over the units when what it strikes through would otherwise hide it.
    if (over) mesh.renderingGroupId = 1;
    along.scaleInPlace(1 / long);
    // Turned about its own length to face the camera as well as it can.
    const look = this.eye.subtract(mesh.position).normalize();
    let up = Vector3.Cross(look, along);
    if (up.lengthSquared() < 1e-4) up = Vector3.Cross(Vector3.Up(), along);
    up.normalize();
    mesh.rotationQuaternion ??= new Quaternion();
    Quaternion.RotationQuaternionFromAxisToRef(along, up, Vector3.Cross(along, up), mesh.rotationQuaternion);
    mesh.scaling.set(long, width, 1);
  }

  arrow(x: number, y: number, z: number, dx: number, dy: number, dz: number, length: number): void {
    const mesh = this.show(this.arrows, x, y, z, 1);
    if (!mesh) return;
    const way = new Vector3(dx, dy, dz).normalize();
    mesh.rotationQuaternion ??= new Quaternion();
    Quaternion.FromUnitVectorsToRef(Vector3.Up(), way, mesh.rotationQuaternion);
    mesh.scaling.setAll(length);
  }

  pillar(x: number, z: number, radius: number, height: number, color: string, alpha: number, time: number): void {
    if (height <= 0.05) return;
    const mesh = this.surface('pillar', x, height / 2, z, color, alpha, 0, time);
    mesh?.scaling.set(radius, height, radius);
  }

  rune(x: number, z: number, radius: number, turn: number, color: string, alpha: number): void {
    const mesh = this.show(this.planes, x, 0.05, z, alpha);
    if (!mesh) return;
    mesh.material = this.flat('rune', color, true);
    mesh.scaling.set(radius * 2, radius * 2, 1);
    mesh.rotationQuaternion = null;
    mesh.rotation.set(FLAT, turn, 0);
  }

  stain(x: number, z: number, radius: number, color: string, alpha: number): void {
    const mesh = this.show(this.planes, x, 0.025, z, alpha);
    if (!mesh) return;
    mesh.material = this.flat('glow', color, false);
    mesh.scaling.set(radius * 2.6, radius * 2.6, 1);
    mesh.rotationQuaternion = null;
    mesh.rotation.set(FLAT, 0, 0);
  }

  ghost(x: number, y: number, z: number, color: string, alpha: number): void {
    const mesh = this.show(this.ghosts, x, y + 0.75, z, alpha);
    if (mesh) mesh.material = this.paint.of(color, true, 0.7);
  }

  tile(cell: Cell, color: string, alpha: number): void {
    const at = cellPoint(cell, this.board);
    const mesh = this.show(this.tiles, at.x, 0.015, at.z, alpha);
    if (!mesh) return;
    mesh.material = this.flat('cell', color, true);
    mesh.rotation.set(FLAT, 0, Math.PI / 6);
  }

  mark(cell: Cell, side: Side, alpha: number): void {
    const at = cellPoint(cell, this.board);
    const mesh = this.show(this.marks[side], at.x, 0.03, at.z, alpha);
    mesh?.rotation.set(FLAT, 0, Math.PI / 6);
  }

  light(x: number, y: number, z: number, color: string, power: number): void {
    this.lit(x, y, z, color, power);
  }

  shine(x: number, y: number, z: number, color: string, power: number): void {
    this.lit(x, y, z, color, this.calm ? power * 0.4 : power);
  }

  // The dimmest lamp goes to a brighter place, unless it is all but where another already is.
  private lit(x: number, y: number, z: number, color: string, power: number): void {
    const wanted = power * this.theme.lights.skill;
    let lamp = this.lamps[0];
    for (const other of this.lamps) {
      if (other.intensity > 0 && Math.hypot(other.position.x - x, other.position.z - z) < 1.8) {
        lamp = other;
        break;
      }
      if (other.intensity < lamp.intensity) lamp = other;
    }
    if (wanted <= lamp.intensity) return;
    lamp.position.set(x, y, z);
    lamp.diffuse.copyFrom(this.color(color));
    lamp.intensity = wanted;
  }

  shake(amount: number): void {
    this.shaking = Math.max(this.shaking, amount);
  }

  unit(id: number, nudge: Nudge): void {
    const all = this.nudges.get(id) ?? {};
    this.nudges.set(id, {
      dx: (all.dx ?? 0) + (nudge.dx ?? 0), dz: (all.dz ?? 0) + (nudge.dz ?? 0), dy: (all.dy ?? 0) + (nudge.dy ?? 0),
      tilt: (all.tilt ?? 0) + (nudge.tilt ?? 0), squash: (all.squash ?? 1) * (nudge.squash ?? 1),
      hidden: all.hidden || nudge.hidden, at: nudge.at ?? all.at,
    });
  }

  private arrowMesh(): Mesh {
    // Head at the origin, pointing up; the shaft trails below it.
    const shaft = CreateCylinder('shaft', { height: 0.8, diameter: 0.055, tessellation: 6 }, this.scene);
    shaft.position.y = -0.5;
    const head = CreateCylinder('head', { height: 0.2, diameterTop: 0, diameterBottom: 0.17, tessellation: 4 }, this.scene);
    head.position.y = -0.1;
    const tail = CreateCylinder('tail', { height: 0.2, diameterTop: 0.05, diameterBottom: 0.2, tessellation: 3 }, this.scene);
    tail.position.y = -0.88;
    const arrow = Mesh.MergeMeshes([shaft, head, tail], true)!;
    arrow.name = 'arrow';
    arrow.material = this.paint.of(this.tints.wood, true);
    return arrow;
  }
}

// The flat pictures, painted once each: white on nothing, tinted by the material.
function picture(paint: CanvasRenderingContext2D, kind: Picture): void {
  const white = Color3.White().toHexString();
  const soft = (x: number, y: number, radius: number, stops: [number, number][]) => {
    const fill = paint.createRadialGradient(x, y, 0, x, y, radius);
    for (const [at, alpha] of stops) fill.addColorStop(at, white + Math.round(alpha * 255).toString(16).padStart(2, '0'));
    paint.fillStyle = fill;
    paint.fillRect(0, 0, 128, 128);
  };
  paint.clearRect(0, 0, 128, 128);
  paint.fillStyle = paint.strokeStyle = white;
  paint.lineCap = paint.lineJoin = 'round';
  if (kind === 'glow') {
    soft(64, 64, 64, [[0, 1], [0.25, 0.6], [1, 0]]);
  } else if (kind === 'spark') {
    soft(64, 64, 30, [[0, 1], [1, 0]]);
    paint.fillStyle = white;
    for (const [x, y] of [[60, 6], [6, 60]]) {
      paint.beginPath();
      paint.ellipse(64, 64, x === 60 ? 5 : 58, y === 6 ? 58 : 5, 0, 0, 2 * Math.PI);
      paint.fill();
    }
  } else if (kind === 'cell') {
    // A cell lit from its edge inwards: the outermost line hard, the middle left almost bare.
    const outline = (radius: number) => {
      paint.beginPath();
      for (let i = 0; i < 6; i++) paint.lineTo(64 + radius * Math.cos((i * Math.PI) / 3), 64 + radius * Math.sin((i * Math.PI) / 3));
      paint.closePath();
    };
    paint.globalAlpha = 0.13;
    outline(63);
    paint.fill();
    for (let i = 0; i < 12; i++) {
      paint.globalAlpha = 0.09;
      paint.lineWidth = 2 + i * 2.6;
      outline(62);
      paint.stroke();
    }
    paint.globalAlpha = 0.85;
    paint.lineWidth = 3;
    outline(60);
    paint.stroke();
    paint.globalAlpha = 1;
  } else if (kind === 'note') {
    paint.lineWidth = 10;
    paint.beginPath();
    paint.ellipse(44, 96, 22, 16, -0.4, 0, 2 * Math.PI);
    paint.fill();
    paint.beginPath();
    paint.moveTo(62, 92);
    paint.lineTo(62, 20);
    paint.quadraticCurveTo(92, 32, 96, 60);
    paint.stroke();
  } else if (kind === 'bubble') {
    soft(64, 64, 56, [[0, 0], [0.7, 0.15], [0.9, 0.9], [1, 0]]);
    soft(46, 46, 16, [[0, 1], [1, 0]]);
  } else if (kind === 'flask') {
    // Round below, a neck and a stopper above, with a lit side.
    paint.fillRect(50, 8, 28, 14);
    paint.fillRect(55, 20, 18, 34);
    paint.beginPath();
    paint.arc(64, 82, 38, 0, 2 * Math.PI);
    paint.fill();
    paint.strokeStyle = `${Color3.Black().toHexString()}8c`;
    paint.lineWidth = 6;
    paint.beginPath();
    paint.arc(64, 82, 36, -1.25, 1.25 + Math.PI);
    paint.stroke();
    paint.fillStyle = `${Color3.Black().toHexString()}59`;
    paint.beginPath();
    paint.arc(64, 82, 32, 0.1, Math.PI - 0.1);
    paint.fill();
  } else if (kind === 'crow' || kind === 'crowIn') {
    // Seen from above, flying up the picture: wings spread for the stroke or swept back after it.
    const swept = kind === 'crowIn';
    const wing = swept
      ? [[64, 44], [80, 40], [92, 52], [100, 78], [104, 104], [94, 96], [84, 86], [70, 76]]
      : [[64, 44], [84, 36], [104, 40], [127, 58], [116, 60], [121, 67], [108, 67], [110, 74], [96, 72], [82, 74], [70, 72]];
    for (const side of [1, -1]) {
      paint.beginPath();
      for (const [x, y] of wing) paint.lineTo(64 + (x - 64) * side, y);
      paint.closePath();
      paint.fill();
    }
    paint.beginPath();
    paint.ellipse(64, 60, 11, 27, 0, 0, 2 * Math.PI);
    paint.ellipse(64, 31, 10, 11, 0, 0, 2 * Math.PI);
    paint.fill();
    // Beak and tail.
    for (const shape of [[[58, 27], [64, 6], [70, 27]], [[56, 76], [48, 108], [57, 114], [71, 114], [80, 108], [72, 76]]]) {
      paint.beginPath();
      for (const [x, y] of shape) paint.lineTo(x, y);
      paint.closePath();
      paint.fill();
    }
  } else if (kind === 'knife') {
    // Point up: blade, guard, grip.
    for (const shape of [
      [[64, 4], [76, 34], [74, 76], [54, 76], [52, 34]], [[46, 76], [82, 76], [82, 83], [46, 83]], [[58, 83], [70, 83], [69, 116], [64, 122], [59, 116]],
    ]) {
      paint.beginPath();
      for (const [x, y] of shape) paint.lineTo(x, y);
      paint.closePath();
      paint.fill();
    }
  } else if (kind === 'star') {
    paint.beginPath();
    for (let i = 0; i < 10; i++) {
      const [a, r] = [(i / 10) * 2 * Math.PI - Math.PI / 2, i % 2 ? 24 : 58];
      paint.lineTo(64 + Math.cos(a) * r, 64 + Math.sin(a) * r);
    }
    paint.closePath();
    paint.fill();
  } else if (kind === 'hand') {
    // Open, fingers up, long and bent like claws.
    paint.lineCap = 'round';
    paint.lineJoin = 'round';
    paint.beginPath();
    paint.ellipse(64, 84, 21, 24, 0, 0, 2 * Math.PI);
    paint.fill();
    for (const [width, ...way] of [
      [11, 48, 74, 34, 46, 40, 16], [12, 58, 66, 52, 34, 57, 4], [12, 70, 66, 74, 34, 72, 4], [11, 80, 74, 94, 46, 90, 18], [12, 46, 92, 22, 82, 16, 58],
    ]) {
      paint.lineWidth = width;
      paint.beginPath();
      paint.moveTo(way[0], way[1]);
      paint.quadraticCurveTo(way[2], way[3], way[4], way[5]);
      paint.stroke();
    }
    paint.fillRect(52, 98, 24, 26);
  } else if (kind === 'feather') {
    paint.beginPath();
    paint.moveTo(64, 10);
    paint.quadraticCurveTo(96, 50, 66, 104);
    paint.quadraticCurveTo(34, 62, 64, 10);
    paint.fill();
    paint.lineWidth = 4;
    paint.beginPath();
    paint.moveTo(66, 100);
    paint.lineTo(70, 122);
    paint.stroke();
  } else if (kind === 'up' || kind === 'down') {
    if (kind === 'down') {
      paint.translate(64, 64);
      paint.rotate(Math.PI);
      paint.translate(-64, -64);
    }
    paint.beginPath();
    for (const [x, y] of [[64, 10], [112, 62], [82, 62], [82, 116], [46, 116], [46, 62], [16, 62]]) paint.lineTo(x, y);
    paint.closePath();
    paint.fill();
    paint.lineWidth = 7;
    paint.strokeStyle = `${Color3.Black().toHexString()}a6`;
    paint.stroke();
    paint.setTransform(1, 0, 0, 1, 0, 0);
  } else {
    paint.lineWidth = 3;
    for (const radius of [60, 48, 26]) {
      paint.beginPath();
      paint.arc(64, 64, radius, 0, 2 * Math.PI);
      paint.stroke();
    }
    for (let i = 0; i < 6; i++) {
      const a = (i / 6) * 2 * Math.PI;
      const b = ((i + 2) / 6) * 2 * Math.PI;
      paint.beginPath();
      paint.moveTo(64 + 48 * Math.cos(a), 64 + 48 * Math.sin(a));
      paint.lineTo(64 + 48 * Math.cos(b), 64 + 48 * Math.sin(b));
      paint.stroke();
    }
    for (let i = 0; i < 16; i++) {
      const a = (i / 16) * 2 * Math.PI;
      paint.fillRect(64 + 54 * Math.cos(a) - 2, 64 + 54 * Math.sin(a) - 2, i % 2 ? 4 : 6, i % 3 ? 6 : 3);
    }
  }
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
