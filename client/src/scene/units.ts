// One unit on the board: its model or pawn, what it holds, the ring of its side, and its pose at a moment.

import type { InstantiatedEntries } from '@babylonjs/core/assetContainer';
import type { AnimationGroup } from '@babylonjs/core/Animations/animationGroup';
import { Quaternion, Vector3 } from '@babylonjs/core/Maths/math.vector';
import { CreateTorus } from '@babylonjs/core/Meshes/Builders/torusBuilder';
import { CreatePlane } from '@babylonjs/core/Meshes/Builders/planeBuilder';
import type { AbstractMesh } from '@babylonjs/core/Meshes/abstractMesh';
import type { Mesh } from '@babylonjs/core/Meshes/mesh';
import { TransformNode } from '@babylonjs/core/Meshes/transformNode';
import type { Scene } from '@babylonjs/core/scene';
import type { Nudge } from '../replay/kit/draw';
import type { Clip, Pose } from '../replay/timeline';
import type { Assets } from './assets';
import type { ClipData, Models, Outfit, WeaponModel } from './models';
import type { Paint } from './paint';
import { pawn, weaponShape } from './shapes';

/** The model files a unit needs. */
export function filesOf(outfit: Outfit): string[] {
  return [outfit.unit?.model, outfit.unit?.shield, outfit.weapon?.model, outfit.offHand?.model]
    .filter((file): file is string => !!file);
}

export class UnitView {
  private readonly root: TransformNode;
  private readonly ring: Mesh;
  private readonly halo: Mesh | null;
  /** The dark under its feet, for when there are no shadows. */
  private readonly patch: Mesh;
  private readonly copies: InstantiatedEntries[] = [];
  private readonly clips = new Map<string, AnimationGroup>();
  /** How high above the ground the unit's bars sit. */
  readonly head: number;

  constructor(
    scene: Scene, paint: Paint, assets: Assets, private readonly models: Models, readonly outfit: Outfit,
    sideColor: string, pawnColor: string,
    /** For our own character: the colour of the second ring that picks it out in a small picture. */
    haloColor: string | null = null,
  ) {
    this.root = new TransformNode('unit', scene);
    const scale = outfit.unit?.scale ?? 1;
    this.head = models.height * scale + 0.35;
    this.ring = CreateTorus('ring', { diameter: 1.35 * Math.min(scale, 1.25), thickness: haloColor === null ? 0.11 : 0.2, tessellation: 32 }, scene);
    this.ring.material = paint.of(sideColor, true);
    this.ring.isPickable = false;
    this.halo = haloColor === null ? null
      : CreateTorus('halo', { diameter: 1.72, thickness: 0.2, tessellation: 32 }, scene);
    if (this.halo) {
      this.halo.material = paint.of(haloColor!, true);
      this.halo.isPickable = false;
      this.halo.setEnabled(false);
    }

    this.patch = CreatePlane('patch', { size: 1.7 * Math.min(scale, 1.25) }, scene);
    this.patch.material = paint.patch();
    this.patch.rotation.x = Math.PI / 2;
    this.patch.isPickable = false;
    this.patch.setEnabled(false);

    if (!outfit.unit) {
      pawn(scene, paint, pawnColor).parent = this.root;
      return;
    }

    const body = assets.copy(outfit.unit.model, outfit.unit.tint);
    this.copies.push(body);
    for (const group of body.animationGroups) this.clips.set(group.name, group);
    const holder = new TransformNode('body', scene);
    holder.parent = this.root;
    for (const node of body.rootNodes) node.parent = holder;
    const bounds = holder.getHierarchyBoundingVectors(true);
    holder.scaling.setAll((models.height * scale) / Math.max(0.1, bounds.max.y - bounds.min.y));
    const nodes = holder.getDescendants(false) as TransformNode[];
    for (const mesh of holder.getChildMeshes()) mesh.alwaysSelectAsActiveMesh = true;

    const hand = (side: 'l' | 'r') => nodes.find((n) => n.name === `handslot.${side}`);
    const give = (weapon: WeaponModel | null, side: 'l' | 'r') => {
      const slot = weapon && hand(weapon.hand ?? side);
      if (!slot) return;
      if (weapon.shape) weaponShape(weapon.shape, scene, paint).parent = slot;
      else if (weapon.model) this.attach(assets.copy(weapon.model), slot);
    };
    give(outfit.weapon, 'r');
    give(outfit.offHand, 'l');
    const shield = outfit.unit.shield && hand('l');
    if (shield) this.attach(assets.copy(outfit.unit.shield!), shield);
  }

  // A file's own root turns it into the engine's axes; inside a model that has been turned already, the
  // pieces go straight into the hand.
  private attach(copy: InstantiatedEntries, slot: TransformNode): void {
    this.copies.push(copy);
    for (const root of copy.rootNodes) {
      for (const piece of root.getChildren() as TransformNode[]) piece.parent = slot;
      root.dispose(true);
    }
  }

  /** What is seen of the body and what it holds. */
  get meshes(): AbstractMesh[] {
    return this.root.getChildMeshes();
  }

  /** What an effect does to the body for this frame, on top of its pose. */
  nudge(by: Nudge | undefined): void {
    this.root.scaling.setAll(1);
    this.root.rotation.z = 0;
    this.root.rotation.x = 0;
    if (!by) return;
    if (by.hidden) {
      this.root.setEnabled(false);
      this.ring.setEnabled(false);
      return;
    }
    if (by.at) {
      this.root.position.x = by.at.x;
      this.root.position.y = 0;
      this.root.position.z = by.at.z;
    }
    this.root.position.x += by.dx ?? 0;
    this.root.position.y += by.dy ?? 0;
    this.root.position.z += by.dz ?? 0;
    this.ring.position.set(this.root.position.x, 0.03, this.root.position.z);
    this.root.scaling.y = by.squash ?? 1;
    this.root.rotation.x = by.tilt ?? 0;
  }

  /** Where the body stands, after any nudge. */
  get spot(): { x: number; y: number; z: number; shown: boolean } {
    const { x, y, z } = this.root.position;
    return { x, y, z, shown: this.root.isEnabled() };
  }

  /** The extra ring of our own character, shown only when the picture is small, and the dark under the feet. */
  mark(on: boolean, dark: boolean): void {
    this.patch.setEnabled(dark && this.root.isEnabled());
    this.patch.position.set(this.root.position.x, 0.02, this.root.position.z);
    this.halo?.setEnabled(on && this.root.isEnabled());
    this.halo?.position.set(this.root.position.x, 0.05, this.root.position.z);
  }

  /** `sample` turns a clip of the timeline into an animation and how far through it, 0-1. */
  pose(pose: Pose, sample: (clip: Clip) => { data: ClipData; part: number }): void {
    this.root.setEnabled(pose.visible);
    this.ring.setEnabled(pose.visible);
    this.halo?.setEnabled(false);
    if (!pose.visible) return;
    this.root.position.set(pose.x, pose.y, pose.z);
    this.root.rotation.y = pose.yaw;
    this.ring.position.set(pose.x, 0.03, pose.z);
    this.apply(sample(pose.clip), 1);
    if (pose.over && pose.over.weight > 0) this.apply(sample(pose.over), pose.over.weight);
  }

  // The animations are never played: each frame reads them at the one moment wanted.
  private apply(at: { data: ClipData; part: number }, weight: number): void {
    const group = this.clips.get(at.data.animation);
    if (!group) return;
    const frame = group.from + (group.to - group.from) * at.part;
    for (const { animation, target } of group.targetedAnimations) {
      const value: unknown = animation.evaluate(frame);
      const now: unknown = target[animation.targetProperty];
      if (value instanceof Quaternion && now instanceof Quaternion) {
        if (weight >= 1) now.copyFrom(value);
        else Quaternion.SlerpToRef(now, value, weight, now);
      } else if (value instanceof Vector3 && now instanceof Vector3) {
        if (weight >= 1) now.copyFrom(value);
        else Vector3.LerpToRef(now, value, weight, now);
      }
    }
  }

  /** Length of an animation in milliseconds, for the ones that run at their own pace. */
  lengthOf(animation: string): number {
    const group = this.clips.get(animation);
    const rate = group?.targetedAnimations[0]?.animation.framePerSecond || 60;
    return group ? ((group.to - group.from) / rate) * 1000 : 1000;
  }

  dispose(): void {
    for (const copy of this.copies) copy.dispose();
    this.root.dispose(false);
    this.ring.dispose();
    this.halo?.dispose();
    this.patch.dispose();
  }
}
