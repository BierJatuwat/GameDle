// The 3D picture of one fight at whatever moment it is asked for.

import { Camera } from '@babylonjs/core/Cameras/camera';
import { FreeCamera } from '@babylonjs/core/Cameras/freeCamera';
import { Engine } from '@babylonjs/core/Engines/engine';
import { SceneInstrumentation } from '@babylonjs/core/Instrumentation/sceneInstrumentation';
import { Color3, Color4 } from '@babylonjs/core/Maths/math.color';
import { Matrix, Vector3 } from '@babylonjs/core/Maths/math.vector';
import { Scene } from '@babylonjs/core/scene';
import { buildPlan, type Plan } from '../replay/kit/plan';
import { render } from '../replay/kit/render';
import type { Scripts } from '../replay/kit/script';
import { cellPoint } from '../replay/hex';
import { between, Playback } from '../replay/playback';
import type { FightState, UnitState } from '../replay/state';
import { buildTimeline, poseAt, type Clip, type Timeline } from '../replay/timeline';
import type { Fight, FightEvent } from '../replay/types';
import { itemsAtWork } from '../../../src/IdleRpg.Web/wwwroot/item-calls.js';
import { Assets } from './assets';
import { buildBoard, type Built } from './board';
import { isCompact } from './detail';
import { EffectLayer, type EffectLooks } from './effects';
import { fitDistance, framing, shapeOf } from './fit';
import { outfit, type ClipData, type Models } from './models';
import { Mood, type Quality } from './mood';
import { Overlay, type Card, type Kind, type Note, type Tag } from './overlay';
import { Paint } from './paint';
import type { Theme } from './theme';
import { filesOf, UnitView } from './units';

/** The camera looks down at half a right angle from behind our side, and never turns. */
const PITCH = Math.PI / 4;
const FOV = 0.6;
const NOTE_MS = 900;
/** What stops a unit acting: shown large over its head for as long as it lasts. */
const CONTROLS = new Set(['stun', 'sleep', 'hold', 'root', 'taunt', 'blind', 'daze', 'dance', 'knockdown']);
const SKILL_MS = 1100;
/** The room a name takes: its height, its edges and each letter, in CSS pixels. */
const SIGN = { high: 23, wide: 20, letter: 7 };
const SIGN_SMALL = { high: 19, wide: 12, letter: 6 };
/** The longest to wait for materials before showing what there is. */
const READY_MS = 3000;
/** The middle and the six corners of a cell, from its middle. */
const HEX: [number, number][] = [
  [0, 0], [0, 0.94], [0, -0.94], [0.81, 0.47], [0.81, -0.47], [-0.81, 0.47], [-0.81, -0.47],
];

/** What a source is called when that unit uses it. */
export type NameOf = (source: string, unitId: number) => string;

export interface Words {
  statuses: Record<string, string>;
  /** One sign per status, for where there is no room for the word. */
  symbols: Record<string, string>;
  miss: string;
  /** Who a unit of our side is, for the card about it. */
  who: { own: string; mate: string; companion: string; shield: string };
  /** Damage and healing that no skill's name goes with. */
  sources: Record<string, string>;
}

export class FightStage {
  private readonly engine: Engine;
  private readonly scene: Scene;
  private readonly camera: FreeCamera;
  private readonly measure: SceneInstrumentation;
  private readonly mood: Mood;
  private readonly paint: Paint;
  private readonly assets: Assets;
  private readonly overlay: Overlay;
  private board: Built | null = null;
  private effects: EffectLayer | null = null;
  private plan: Plan | null = null;
  /** Less shaking and flashing. */
  calm = false;
  quality: Quality = 'high';

  /** The scenes drawn for a skill, for the page that shows them one at a time. */
  scenesOf(source: string): Plan['scenes'] {
    return this.plan?.scenes.filter((scene) => scene.source === source) ?? [];
  }
  private units = new Map<number, UnitView>();
  private fight: Fight | null = null;
  private timeline: Timeline | null = null;
  private playback: Playback | null = null;
  private nameOf: NameOf = (source) => source;
  /** Our own character: the first of the party. */
  private own: number | null = null;
  /** The unit under the pointer, and the one that was pressed. */
  private hovered: number | null = null;
  private pressed: number | null = null;
  /** Those alive in the last picture. */
  private living = new Set<number>();
  private compact = false;
  /** When the quality last changed, until its materials are ready. */
  private changing = 0;
  /** Counts the fights asked for, so that only the latest is put on the board. */
  private asked = 0;

  constructor(
    private readonly canvas: HTMLCanvasElement, container: ShadowRoot, private readonly theme: Theme,
    private readonly models: Models, private readonly looks: EffectLooks, private readonly words: Words,
    private readonly scripts: Scripts, private readonly kinds: Record<string, Kind>, base: string,
  ) {
    this.engine = new Engine(canvas, true, { stencil: true, loseContextOnDispose: true }, true);
    this.scene = new Scene(this.engine);
    this.scene.clearColor = Color4.FromColor3(Color3.FromHexString(theme.background), 1);
    this.scene.skipPointerMovePicking = true;
    this.measure = new SceneInstrumentation(this.scene);
    this.camera = new FreeCamera('camera', Vector3.Zero(), this.scene);
    this.camera.fov = FOV;
    this.camera.fovMode = Camera.FOVMODE_VERTICAL_FIXED;

    // One that is being made anew is not drawn as it was: it would look for what is no longer there.
    this.scene.onNewMaterialAddedObservable.add((material) => (material.allowShaderHotSwapping = false));
    this.mood = new Mood(this.scene, this.camera, theme);
    this.paint = new Paint(this.scene, theme.lights.reach, theme.models.shade);
    this.assets = new Assets(this.scene, base, theme);
    this.overlay = new Overlay(container, theme);
    canvas.addEventListener('pointermove', (e) => (this.hovered = this.unitAt(e.offsetX, e.offsetY)));
    canvas.addEventListener('pointerleave', () => (this.hovered = null));
    canvas.addEventListener('pointerdown', (e) => {
      const at = this.unitAt(e.offsetX, e.offsetY);
      this.pressed = at === this.pressed ? null : at;
    });
  }

  /**
   * Takes on a fight: loads what its units need and stands them on a fresh board. False when another was
   * asked for, or the stage was taken down, before that was done.
   */
  async show(fight: Fight, nameOf: NameOf): Promise<boolean> {
    const turn = ++this.asked;
    const outfits = new Map(
      Object.entries(fight.units).map(([id, look]) => [Number(id), outfit(this.models, look)]));
    await this.assets.load([
      ...[...outfits.values()].flatMap(filesOf),
      ...this.theme.props.flatMap((p) => (p.model ? [p.model] : [])),
    ]);
    if (turn !== this.asked) return false;
    this.clear();
    this.fight = fight;
    this.nameOf = nameOf;
    this.hovered = this.pressed = null;
    this.timeline = buildTimeline(fight.events, fight.board, fight.durationMs);
    this.playback = new Playback(fight.events);
    if (!this.board) {
      this.board = buildBoard(this.scene, this.paint, this.assets, this.theme, fight.board, PITCH);
      this.mood.tend(this.board.lights);
      this.mood.cast(this.board.casters);
    }
    this.effects ??= new EffectLayer(this.scene, this.paint, this.theme, fight.board, this.scripts.tints);
    this.plan = buildPlan(fight, this.scripts, this.looks);
    const kindOf = (id: number) => fight.units[id]?.kind;
    this.own = [...this.timeline.tracks.values()].find((t) => t.side === 'player' && kindOf(t.id) === 'character')?.id ?? null;
    for (const track of this.timeline.tracks.values()) {
      const worn = outfits.get(track.id) ?? outfit(this.models, undefined);
      const view = new UnitView(
        this.scene, this.paint, this.assets, this.models, worn,
        this.theme.sides[track.id === this.own ? 'own' : kindOf(track.id) === 'companion' ? 'companion' : track.side],
        this.theme.board.rim, track.id === this.own ? this.theme.ui['--ui-crit'] : null);
      this.units.set(track.id, view);
      this.mood.cast(view.meshes);
    }
    this.compact = isCompact(this.canvas.clientWidth, this.canvas.clientHeight);
    this.settle();
    // The board appears whole, not piece by piece as its materials are made ready.
    await Promise.race([this.scene.whenReadyAsync(), new Promise((done) => setTimeout(done, READY_MS))]);
    return turn === this.asked;
  }

  get start(): number {
    return this.timeline?.start ?? 0;
  }

  get end(): number {
    return this.timeline?.end ?? 0;
  }

  state(t: number): FightState | null {
    return this.playback?.at(t) ?? null;
  }

  draw(t: number): void {
    const { fight, timeline } = this;
    if (!fight || !timeline) return;
    const state = this.state(t)!;
    this.compact = isCompact(this.canvas.clientWidth, this.canvas.clientHeight);
    this.board!.around.setEnabled(!this.compact);
    this.settle();
    this.mood.begin(t, this.calm);
    this.board!.waver(t);
    this.aim();
    const effects = this.effects!;
    effects.begin(this.camera.position, PITCH, this.calm, this.mood.linear, this.quality);
    render(this.plan!, t, effects, { calm: this.calm, still: this.compact });
    for (const [id, view] of this.units) {
      const pose = poseAt(timeline, timeline.tracks.get(id)!, t);
      view.pose(pose, (clip) => this.sample(view, clip));
      view.nudge(effects.nudges.get(id));
      view.mark(this.compact, this.mood.patches);
    }
    if (effects.shaking > 0) {
      this.camera.position.x += Math.sin(t * 0.09) * effects.shaking;
      this.camera.position.y += Math.cos(t * 0.12) * effects.shaking;
    }
    // While the materials are made ready for another quality the last picture stays: half of them would
    // still be looking for shadows that are gone.
    if (this.changing > 0 && !this.scene.isReady() && performance.now() - this.changing < READY_MS) return;
    this.changing = 0;
    // A frame is told to the engine from start to end: what it puts off until the end of one is only done
    // then, and would otherwise pile up for every fight shown.
    this.engine.beginFrame();
    this.scene.render();
    this.engine.endFrame();
    this.write(t, state);
  }

  // A small picture has no room for the finest, and is there to leave the machine to other things.
  private settle(): void {
    this.mood.shrink(this.compact);
    if (this.mood.set(this.compact && this.quality === 'high' ? 'medium' : this.quality)) this.changing = performance.now();
  }

  private sample(view: UnitView, { name, time, phase }: Clip): { data: ClipData; part: number } {
    const { clips } = this.models;
    const { weapon } = view.outfit;
    const named = name === 'idle' ? weapon?.idle ?? 'idle'
      : name === 'attack' ? weapon?.attack ?? 'slice'
      : name;
    const data = clips[named] ?? clips['idle'];
    const length = data.lengthMs ?? view.lengthOf(data.animation);
    let part = data.loop ? (((time % length) + length) % length) / length : Math.max(0, Math.min(1, time / length));
    if (phase !== undefined) {
      // The moment the animation strikes is put on the moment of the event.
      const impact = data.impact ?? 0.5;
      part = phase < 1 ? impact * phase : impact + (1 - impact) * Math.min(1, phase - 1);
    }
    return { data, part };
  }

  // The whole board, always, seen from the same side.
  private aim(): void {
    const { fight, canvas } = this;
    const aspect = canvas.clientWidth / Math.max(1, canvas.clientHeight);
    const target = new Vector3(0, 0.6, 0);
    const distance = fitDistance(
      framing(fight!.board, this.compact), [target.x, target.y, target.z], PITCH, FOV, aspect,
      this.compact ? 0.01 : 0.04);
    this.camera.position.set(
      target.x, target.y + distance * Math.sin(PITCH), target.z - distance * Math.cos(PITCH));
    this.camera.setTarget(target);
  }

  /** Where every cell's middle and corners are on the page, for checking that all of them are in view. */
  cellsOnScreen(): { x: number; y: number }[] {
    const points: { x: number; y: number }[] = [];
    const { board } = this.fight!;
    for (let row = 0; row < board.rows; row++) {
      for (let col = 0; col < board.cols; col++) {
        const at = cellPoint({ col, row }, board);
        for (const [dx, dz] of HEX) points.push(this.project(at.x + dx, 0, at.z + dz));
      }
    }
    return points;
  }

  /** Where a point of the board is on the page, in CSS pixels. */
  private project(x: number, y: number, z: number): { x: number; y: number } {
    const at = Vector3.Project(
      new Vector3(x, y, z), Matrix.IdentityReadOnly, this.scene.getTransformMatrix(),
      this.camera.viewport.toGlobal(this.canvas.clientWidth, this.canvas.clientHeight));
    return { x: Math.round(at.x), y: Math.round(at.y) };
  }

  private write(t: number, state: FightState): void {
    const { fight } = this;
    const tags: Tag[] = [];
    const above = (id: number, lift = 0) => {
      const view = this.units.get(id)!;
      const { x, y, z, shown } = view.spot;
      return { shown, at: this.project(x, y + view.head + lift, z) };
    };
    let card: Card | null = null;
    this.living = new Set([...state.units.values()].filter((unit) => !unit.dead).map((unit) => unit.id));
    const told = this.hovered ?? this.pressed;
    for (const unit of state.units.values()) {
      if (unit.dead) continue;
      const { shown, at } = above(unit.id);
      if (!shown) continue;
      const look = fight!.units[unit.id];
      const { statuses, symbols } = this.words;
      const kind = unit.side === 'enemy' ? this.kinds[unit.name] ?? null : null;
      if (unit.id === told) card = this.cardOf(unit, kind, at);
      tags.push({
        x: at.x, y: at.y, hp: unit.hp / unit.maxHp, shield: unit.shield / unit.maxHp, enemy: unit.side === 'enemy',
        big: [...unit.statuses.keys()].filter((status) => CONTROLS.has(status))
          .map((status) => symbols[status] ?? '•').join(''),
        statuses: [...unit.statuses]
          .filter(([status]) => !CONTROLS.has(status))
          .map(([status, stacks]) =>
            (this.compact ? symbols[status] ?? '•' : statuses[status] ?? status) + (stacks > 1 ? `×${stacks}` : ''))
          .join(this.compact ? '' : ' '),
        name: this.compact || this.units.get(unit.id)!.outfit.unit ? null   : look?.ref ?? unit.name,
        kind,
      });
    }
    this.overlay.draw(tags, this.notes(t, fight!.events, above), this.compact);
    this.overlay.tell(card, this.canvas.clientWidth, this.canvas.clientHeight);
  }

  private cardOf(unit: UnitState, kind: Kind | null, at: { x: number; y: number }): Card {
    const look = this.fight!.units[unit.id];
    const { statuses, who } = this.words;
    const shield = unit.shield > 0 ? ` · ${who.shield} ${unit.shield}` : '';
    return {
      x: at.x, y: at.y + 30,
      title: `${kind?.label ?? unit.name} #${unit.id}`,
      hp: `HP ${unit.hp} / ${unit.maxHp}${shield}`,
      statuses: [...unit.statuses].map(([id, stacks]) => (statuses[id] ?? id) + (stacks > 1 ? ` ×${stacks}` : '')).join(', '),
      about: kind?.about ?? (unit.id === this.own ? `${who.own} · ${look?.class ?? ''}`
        : look?.kind === 'companion' ? who.companion : look?.class ? `${who.mate} · ${look.class}` : ''),
    };
  }

  /** The unit whose body is at a point of the canvas; of several, the one in front. */
  private unitAt(px: number, py: number): number | null {
    let best: { id: number; y: number } | null = null;
    for (const [id, view] of this.units) {
      const { x, y, z, shown } = view.spot;
      if (!shown || !this.living.has(id)) continue;
      const foot = this.project(x, y, z);
      const head = this.project(x, y + view.head, z);
      const half = Math.max(12, (foot.y - head.y) * 0.38);
      if (Math.abs(px - foot.x) > half || py < head.y - 14 || py > foot.y + 10) continue;
      if (!best || foot.y > best.y) best = { id, y: foot.y };
    }
    return best?.id ?? null;
  }

  private notes(
    t: number, events: readonly FightEvent[],
    above: (id: number, lift?: number) => { at: { x: number; y: number } },
  ): Note[] {
    const notes: Note[] = [];
    // One column per unit, so that several numbers at once do not sit on one another.
    const stacked = new Map<number, number>();
    for (const e of between(events, t - SKILL_MS, t)) {
      const age = t - e.t;
      const id = e.type === 'cast' || e.type === 'castStart' ? e.unitId! : e.type === 'miss' || e.type === 'damage' ||
        e.type === 'heal' ? e.targetId! : null;
      if (id === null || !this.units.has(id)) continue;
      const side = this.timeline!.tracks.get(id)!.side;
      // A small picture keeps the names of our own skills, and of numbers only critical hits and healing.
      if (this.compact && (e.type === 'cast' || e.type === 'castStart') && side !== 'player') continue;
      if (this.compact && (e.type === 'miss' || (e.type === 'damage' && !e.crit))) continue;
      if (e.type === 'cast' || e.type === 'castStart') {
        const { at } = above(id, 0.75);
        notes.push({ x: at.x, y: at.y, text: this.nameOf(e.skillId!, id), kind: 'skill', fade: 1 });
        continue;
      }
      if (age >= NOTE_MS) continue;
      const nth = stacked.get(id) ?? 0;
      stacked.set(id, nth + 1);
      const { at } = above(id, 0.2);
      const enemy = side === 'enemy';
      const x = at.x + ((nth % 3) - 1) * 34;
      let y = at.y - Math.round((age / NOTE_MS) * 34) - Math.floor(nth / 3) * 16;
      // Units stand close: a number that would lie on another goes above it.
      while (notes.some((n) => n.kind !== 'skill' && Math.abs(n.x - x) < 32 && Math.abs(n.y - y) < 15)) y -= 15;
      notes.push({
        x,
        y,
        fade: Math.min(1, (NOTE_MS - age) / 300),
        kind: e.type === 'miss' ? 'miss' : e.type === 'heal' ? 'heal' : e.crit ? 'crit' : enemy ? 'damage' : 'hurt',
        text: e.type === 'miss' ? this.words.miss : e.type === 'heal' ? `+${e.amount}` : e.crit ? `${e.amount}!` : `${e.amount}`,
      });
    }
    this.nameItems(notes, between(events, t - SKILL_MS, t), above);
    return notes;
  }

  // The items at work, over whoever wears them: above the name of a skill, and clear of the names nearby.
  private nameItems(
    notes: Note[], recent: readonly FightEvent[], above: (id: number, lift?: number) => { at: { x: number; y: number } },
  ): void {
    const { high, wide, letter } = this.compact ? SIGN_SMALL : SIGN;
    const signs = notes.filter((note) => note.kind === 'skill');
    for (const { unitId, items } of itemsAtWork(recent, this.fight)) {
      if (!this.units.has(unitId) || (this.compact && this.timeline!.tracks.get(unitId)!.side !== 'player')) continue;
      const { at } = above(unitId, 0.75);
      for (const { item } of items) {
        const text = this.nameOf(item, unitId);
        const half = (length: number) => (wide + length * letter) / 2;
        let y = at.y;
        const lying = () => signs.find((sign) => Math.abs(sign.y - y) < high &&
          Math.abs(sign.x - at.x) < half(sign.text.length) + half(text.length));
        for (let sign = lying(); sign; sign = lying()) y = sign.y - high;
        const note: Note = { x: at.x, y, text, kind: 'item', fade: 1 };
        signs.push(note);
        notes.push(note);
      }
    }
  }

  /** Height over width of a picture that the board fills. */
  get shape(): number {
    const board = this.fight?.board;
    return board ? shapeOf(framing(board, true), PITCH) : 0.75;
  }

  resize(): void {
    this.engine.resize();
  }

  /** Numbers for ?stats=1 and for checking that nothing piles up from fight to fight. */
  counts(): { meshes: number; materials: number; textures: number; buffers: number; drawCalls: number; quality: Quality } {
    return {
      meshes: this.scene.meshes.length,
      materials: this.scene.materials.length,
      textures: this.scene.textures.length,
      // Everything held by the graphics card, shadows and the steps of the finished picture included.
      buffers: this.engine.getLoadedTexturesCache().length,
      quality: this.mood.level,
      drawCalls: this.measure.drawCallsCounter.current,
    };
  }

  private clear(): void {
    for (const view of this.units.values()) {
      this.mood.release(view.meshes);
      view.dispose();
    }
    this.units.clear();
  }

  dispose(): void {
    this.asked++;
    this.clear();
    this.overlay.dispose();
    this.mood.dispose();
    this.scene.dispose();
    this.engine.dispose();
  }
}
