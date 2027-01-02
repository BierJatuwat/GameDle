// Turns the event log into scenes: one for each thing that is seen done, with its moment, its places and
// the steps that draw it. The moment of the event stays the moment of the blow; a wind-up is shortened to
// the room there really is before it, and everything after plays in full.

import { cellPoint, distance } from '../hex';
import { buildTimeline, INTRO_MS, positionAt } from '../timeline';
import { itemOf } from '../../../../src/IdleRpg.Web/wwwroot/item-calls.js';
import type { Board, Cell, Fight, FightEvent, Side, SourceLook } from '../types';
import { bodiless, COPY_GAP_MS, ITEM_LAG_MS, ITEM_SCALE, onward, parted, smaller, spark, SPARK_GAP_MS } from './items';
import type { Place, Tints } from './pieces';
import { genericKind, stepsFor, type Anchor, type GenericKind, type Script, type Scripts, type Step } from './script';
import { marksOf } from '../../../../src/IdleRpg.Web/wwwroot/marks.js';

export interface Spot {
  place: Place;
  unitId: number | null;
  /** 0 for the first to be reached, then 1, and so on: what a stagger goes by. */
  order: number;
  /** Where what reaches it comes from, when not from the caster. */
  from?: Place;
  cell?: Cell;
}

export interface Scene {
  /** The skill or damage source. */
  source: string;
  unitId: number;
  side: Side;
  /** The item or set behind it, or null. */
  item: string | null;
  /** The moment of the blow: that of the event, or a little later for what an item sends out. */
  impact: number;
  start: number;
  end: number;
  /** When the caster was stopped before the moment, so that the wind-up ends there. */
  cut: number | null;
  color: string;
  /** The element it is made of, or null: what decides how fire, frost and the rest are drawn. */
  nature: string | null;
  from: Place;
  land: Place;
  spots: Record<Anchor, Spot[]>;
  /** The cells of the event, which and only which light up. */
  cells: Spot[];
  ripple: number;
  steps: Step[];
  /** How much room there was for the wind-up, against how much the steps ask for: 0 to 1. */
  windup: number;
  /** When what stays was over, for a scene that stays; what is left of it is seen going after that. */
  over: number | null;
  /** Each one it hurt while it stayed, with the moment. */
  hits: { t: number; targetId: number }[];
  /** How many of it there are on whoever has it, from each moment on. */
  stacks: { t: number; count: number }[];
  /** Whether its light may flash: no more than three flashes come in a second. */
  flash: boolean;
  /** The plain kind it was given, or null when the skill has a script of its own. */
  generic: GenericKind | null;
}

/** The warning on the cells of a skill that is waited for. */
export interface Wait {
  unitId: number;
  side: Side;
  start: number;
  impact: number;
  end: number;
  cells: Cell[];
}

export interface Plan {
  tints: Tints;
  scenes: Scene[];
  waits: Wait[];
  /** Where a unit is at a moment, on its way between cells too. */
  whereIs(unitId: number, t: number): Place;
}

export interface Colors {
  colors: Record<string, string>;
  neutral: string;
}

/** How long a lit cell and the last of a scene linger. */
export const CELL_MS = 700;
const ARROW_MS = 900;
/** Element tags that say nothing of how a thing looks. */
const PLAIN = new Set(['untyped', 'elemental']);

const elementOf = (look: SourceLook | undefined): string | null =>
  look?.element.find((element) => !PLAIN.has(element)) ?? null;

/** The least time between one flash of light and the next. */
export const FLASH_GAP_MS = 334;
const MOVES = new Set(['move', 'jump', 'mobility']);
const RESULTS = new Set(['damage', 'miss', 'heal', 'shieldGain', 'statusApply', 'modifierApply']);

export function buildPlan(fight: Fight, scripts: Scripts, colors: Colors): Plan {
  const { events, board } = fight;
  const scenes: Scene[] = [];
  const waits: Wait[] = [];
  const cells = new Map<number, Cell>();
  const sides = new Map<number, Side>();
  const acted = new Map<number, number>();
  const pending = new Map<number, { wait: Wait; event: FightEvent }>();
  // Scenes of this moment by caster and source, so that what a skill does is drawn once.
  let now = -1;
  let here = new Map<string, Scene>();
  const areas = new Map<number, Scene>();
  const at = new Map<FightEvent, Cell>();
  const facings = new Map<number, number>();
  // Copies seen this moment, by unit and source, and when an item last sparked.
  let copies = new Map<string, { nth: number; of: number }>();
  const sparked = new Map<string, number>();

  const point = (cell: Cell): Place => cellPoint(cell, board);
  const timeline = buildTimeline(events, board, 0);
  const whereIs = (unitId: number, t: number): Place => positionAt(timeline, timeline.tracks.get(unitId)!, t);
  /** The name a script goes by: a skill of an item has that of the skill. */
  const scriptOf = (source: string): Script | undefined => scripts.items[source] ?? scripts.skills[source.slice(source.lastIndexOf('/') + 1)];
  const colorOf = (source: string, step?: 'heal' | 'shield'): string => {
    const look = fight.looks[source];
    const element = step ?? elementOf(look);
    if (element && Object.hasOwn(colors.colors, element)) return colors.colors[element];
    const own = look?.classes?.[0];
    return own && Object.hasOwn(scripts.classColors, own) ? scripts.classColors[own] : colors.neutral;
  };
  const poseOf = (source: string, unitId: number, apart: number): 'melee' | 'ranged' =>
    fight.looks[source]?.poses?.[unitId] ?? (apart <= 1 ? 'melee' : 'ranged');

  const make = (unitId: number, source: string, impact: number, steps: Step[], options: Partial<{
    targets: number[]; area: Cell[]; from: Cell; land: Cell; cut: number; color: string; ripple: number;
    generic: GenericKind | null; wind: number; item: string | null; blows: number[];
  }> = {}): Scene => {
    const fromCell = options.from ?? cells.get(unitId)!;
    const landCell = options.land ?? cells.get(unitId)!;
    const from = point(fromCell);
    const land = point(landCell);
    const covered = (options.area ?? []).map((cell) => ({ cell, steps: distance(fromCell, cell) }));
    const nearest = Math.min(...covered.map((c) => c.steps));
    const spotsOfCells: Spot[] = covered.map((c) => ({
      place: point(c.cell), cell: c.cell, unitId: null, order: c.steps - nearest,
    }));
    const targets: Spot[] = (options.targets ?? []).map((id, order) => ({
      place: point(cells.get(id)!), unitId: id, order, cell: cells.get(id)!,
    }));
    const aimed = targets[0] ?? spotsOfCells[0] ?? { place: land, unitId: null, order: 0 };
    const blows: Spot[] = (options.blows ?? []).map((id, order) => ({ ...targets.find((spot) => spot.unitId === id) ?? aimed, order }));
    const centre = spotsOfCells.length === 0 ? aimed.place : {
      x: spotsOfCells.reduce((sum, s) => sum + s.place.x, 0) / spotsOfCells.length,
      z: spotsOfCells.reduce((sum, s) => sum + s.place.z, 0) / spotsOfCells.length,
    };
    const far = [...spotsOfCells, ...targets].sort((a, b) =>
      Math.hypot(b.place.x - from.x, b.place.z - from.z) - Math.hypot(a.place.x - from.x, a.place.z - from.z))[0];
    const one = (place: Place, id: number | null): Spot[] => [{ place, unitId: id, order: 0 }];

    // The room for the wind-up: since the last thing this unit did, or the whole of a cast time.
    const asked = Math.max(0, ...steps.map((step) => -step.at));
    const room = options.wind ?? Math.max(0, impact - (acted.get(unitId) ?? -INTRO_MS));
    const windup = asked === 0 ? 1 : Math.min(1, room / asked);
    const scene: Scene = {
      source, item: options.item ?? null, unitId, side: sides.get(unitId) ?? 'player', impact, cut: options.cut ?? null,
      color: options.color ?? colorOf(source), nature: elementOf(fight.looks[source]),
      from, land, cells: spotsOfCells, ripple: options.ripple ?? 0, steps, windup, flash: true, over: null, hits: [], stacks: [],
      generic: options.generic ?? null,
      spots: {
        caster: one(from, unitId),
        land: one(land, unitId),
        target: [aimed],
        targets: targets.length > 0 ? targets : [aimed],
        cells: spotsOfCells.length > 0 ? spotsOfCells : [aimed],
        center: one(centre, null),
        end: one(far?.place ?? aimed.place, far?.unitId ?? null),
        hits: blows.length > 0 ? blows : [aimed],
        chain: targets.map((target, i) => ({ ...target, from: i === 0 ? from : targets[i - 1].place })),
      },
      start: impact, end: impact,
    };
    let start = impact;
    let end = impact + (spotsOfCells.length > 0 ? CELL_MS : 0);
    for (const step of steps) {
      const last = Math.max(0, ...scene.spots[step.on].map((spot) => delayOf(scene, spot, step)));
      start = Math.min(start, timeOf(scene, step.at));
      end = Math.max(end, timeOf(scene, step.at + step.ms) + last);
    }
    scene.start = start;
    scene.end = end + Math.max(0, ...spotsOfCells.map((s) => s.order)) * scene.ripple;
    scenes.push(scene);
    return scene;
  };

  const plain = (kind: GenericKind) => scripts.generic[kind].any!;

  // What a use of a skill brought about, at the same moment and before it goes out again.
  const results = (at: number, unitId: number, source: string): FightEvent[] => {
    const found: FightEvent[] = [];
    for (let i = at + 1; i < events.length && events[i].t === events[at].t; i++) {
      const e = events[i];
      if (e.type === 'autoCast' && e.unitId === unitId && e.skillId === source) break;
      if (RESULTS.has(e.type) && e.unitId === unitId && (e.sourceId ?? e.skillId) === source) found.push(e);
    }
    return found;
  };
  /** Whom it was used on. One who strikes and gains something by it is not among those struck. */
  const reached = (found: readonly FightEvent[], unitId: number, source: string): number[] => {
    const ids = [...new Set(found.map((r) => r.targetId!))];
    const others = ids.filter((id) => id !== unitId);
    return fight.looks[source]?.targets === 'enemies' && others.length > 0 ? others : ids;
  };
  const blowsOf = (found: readonly FightEvent[]): number[] =>
    found.filter((e) => e.type === 'damage' || e.type === 'miss').map((e) => e.targetId!);
  // The move a unit made at this very moment: from where to where.
  const movedAt = (index: number, unitId: number): { from: Cell; to: Cell } | null => {
    let from: Cell | null = null;
    let to: Cell | null = null;
    const t = events[index].t;
    let i = index;
    while (i > 0 && events[i - 1].t === t) i--;
    for (; i < events.length && events[i].t === t; i++) {
      const e = events[i];
      if (MOVES.has(e.type) && e.unitId === unitId) {
        from ??= e.from!;
        to = e.to!;
      }
    }
    return from ? { from, to: to! } : null;
  };

  const wornAt = (unitId: number, item: string | null) =>
    scripts.slots[(item && fight.gear?.[unitId]?.worn[item]) ?? 'body'] ?? scripts.slots['body'];

  // How many times in all a skill goes out at this moment, and the item that makes it.
  const repeats = (index: number, unitId: number, source: string): { of: number; item: string | null } => {
    const again = [];
    for (let i = index; i < events.length && events[i].t === events[index].t; i++) {
      const e = events[i];
      if (e.type === 'autoCast' && e.reason === 'copy' && e.unitId === unitId && e.skillId === source) again.push(e);
    }
    return { of: 1 + again.length, item: again.length > 0 ? itemOf(again[0], fight) : null };
  };
  const apart = (steps: readonly Step[], unitId: number, item: string | null, nth: number, of: number) =>
    parted(steps, nth, of, wornAt(unitId, item), facings.get(unitId) ?? 0);

  // The tiles the weapon added to this use of the skill, told right after it at the same moment.
  const widened = (index: number, unitId: number, source: string): Cell[] => {
    for (let i = index + 1; i < fight.events.length && fight.events[i].t === fight.events[index].t; i++) {
      const e = fight.events[i];
      if (e.type === 'weaponReach' && e.unitId === unitId && e.skillId === source) return e.cells ?? [];
    }
    return [];
  };

  const used = (index: number, e: FightEvent, source: string): Scene => {
    const unitId = e.unitId!;
    const outcome = results(index, unitId, source);
    const targets = reached(outcome, unitId, source);
    if (e.targetId && !targets.includes(e.targetId)) targets.unshift(e.targetId);
    const moved = movedAt(index, unitId);
    const covered = [...(e.cells ?? []), ...widened(index, unitId, source)];
    const fromCell = moved?.from ?? cells.get(unitId)!;
    const aim = targets.length > 0 ? cells.get(targets[0])! : covered[0] ?? fromCell;
    const pose = poseOf(source, unitId, distance(fromCell, aim));
    const script = scriptOf(source);
    const written = stepsFor(script, pose);
    const kind = written ? null : genericKind(fight.looks[source], pose);
    const waited = pending.get(unitId);
    const chosen = script ?? scripts.generic[kind!];
    const again = repeats(index, unitId, source);
    const steps = written ?? plain(kind!);
    const scene = make(unitId, source, e.t, again.of > 1 ? apart(steps, unitId, again.item, 0, again.of) : steps, {
      targets, blows: blowsOf(outcome), area: covered, from: fromCell, land: moved?.to ?? cells.get(unitId)!, ripple: chosen.ripple,
      generic: kind,
      color: kind === 'heal' ? colorOf(source, 'heal') : undefined,
      wind: waited ? e.t - waited.wait.start : undefined,
    });
    if (waited) {
      waited.wait.impact = e.t;
      waited.wait.end = e.t;
      pending.delete(unitId);
    }
    return scene;
  };


  // What goes out with nobody choosing it. An item's attack starts from the first cell of the event, whom it was
  // set off against, and goes on away from whoever wears the item; its help starts from the wearer. The wearer
  // goes on with what it was doing.
  const sent = (index: number, e: FightEvent): Scene => {
    const unitId = e.unitId!;
    const source = e.skillId!;
    const key = `${unitId}/${source}`;
    const item: string | null = itemOf(e, fight);
    const byItem = source !== source.replace(/^(item|set):/, '');
    const look = fight.looks[source];
    const holder = cells.get(unitId)!;
    const covered = e.cells ?? [];
    const strikes = byItem && look?.targets !== 'allies' && look?.targets !== 'self';
    const from = strikes ? covered[0] ?? holder : holder;
    // Of an area, only those in it: what an earlier one left burning elsewhere is none of its doing.
    const inside = (id: number) => covered.length < 2 || covered.some((cell) => distance(cell, cells.get(id)!) === 0);
    const targets = reached(results(index, unitId, source), unitId, source).filter(inside);
    if (e.targetId && !targets.includes(e.targetId)) targets.unshift(e.targetId);
    const nth = e.reason === 'copy' ? (copies.get(key)?.nth ?? 0) + 1 : 0;
    const of = copies.get(key)?.of ?? 1 + (nth && repeats(index, unitId, source).of - 1);
    copies.set(key, { nth, of });

    const pose = poseOf(source, unitId, distance(holder, from));
    const script = scriptOf(source);
    const written = stepsFor(script, pose);
    const kind = written ? null : genericKind(look, pose);
    const chosen = script ?? scripts.generic[kind!];
    const bare = bodiless(written ?? plain(kind!));
    const steps = byItem ? smaller(bare) : apart(bare, unitId, item, nth, of);
    const asked = Math.max(ITEM_LAG_MS, ...steps.map((step) => -step.at));
    if (item) steps.push(spark(wornAt(unitId, item), facings.get(unitId) ?? 0, -asked));
    // A copy is wound up along with the first and lands after it.
    const first = byItem ? null : here.get(key);
    const scene = make(unitId, source, e.t + (byItem ? ITEM_LAG_MS : 0) + nth * COPY_GAP_MS, steps, {
      targets, blows: blowsOf(results(index, unitId, source)).filter(inside), area: covered, from, land: holder, item, generic: kind,
      ripple: (chosen.ripple ?? 0) * (byItem ? ITEM_SCALE : 1),
      color: kind === 'heal' ? colorOf(source, 'heal') : undefined,
      wind: first ? asked * first.windup : ITEM_LAG_MS,
    });
    if (!strikes) return scene;
    // Whatever flies at someone comes from the item, not out of the cell it lands on.
    const start = point(from);
    const { spots } = scene;
    for (const spot of [...spots.target, ...spots.targets, ...spots.center, spots.chain[0], ...spots.hits]) if (spot) spot.from = scene.land;
    for (const spot of scene.cells) if (spot.order === 0) spot.from = scene.land;
    spots.caster[0].unitId = null;
    const [end] = spots.end;
    if (Math.hypot(end.place.x - start.x, end.place.z - start.z) < 0.1) spots.end = [{ ...end, place: onward(scene.land, start) }];
    return scene;
  };

  // The spark of an item that does something by itself: heals, shields, strengthens or weakens.
  const sparks = (e: FightEvent): void => {
    const item: string | null = itemOf(e, fight);
    if (!item || e.type === 'autoCast') return;
    const key = `${e.unitId}/${item}`;
    if (here.has(key)) return;
    if (e.t - (sparked.get(key) ?? -Infinity) < SPARK_GAP_MS) return;
    sparked.set(key, e.t);
    make(e.unitId!, item, e.t, [spark(wornAt(e.unitId!, item), facings.get(e.unitId!) ?? 0, 0)], {
      item, wind: 0, color: colorOf(e.sourceId!, e.type === 'heal' ? 'heal' : e.type === 'shieldGain' ? 'shield' : undefined),
    });
  };

  // What stays on someone: a status, or what a skill that says how it looks there has left. One picture from
  // the first of it until the last is gone.
  const held = new Map<string, { scene: Scene; parts: Set<string> }>();
  const hold = (e: FightEvent, key: string, steps: Step[] | undefined, piece: string, source: string): void => {
    if (!steps) return;
    let on = held.get(key);
    if (!on) {
      const scene = make(e.unitId!, source, e.t, steps, { targets: [e.targetId!], from: cells.get(e.targetId!)!, wind: 0 });
      scene.end = Infinity;
      // Not the act itself, which has a scene of its own, but what it left.
      scene.source = `${piece} of ${source}`;
      held.set(key, (on = { scene, parts: new Set() }));
    }
    on.parts.add(piece);
    on.scene.stacks.push({ t: e.t, count: e.stacks ?? 1 });
  };
  const letGo = (key: string, t: number, piece?: string): void => {
    const on = held.get(key);
    if (!on) return;
    if (piece === undefined) on.parts.clear();
    else on.parts.delete(piece);
    if (on.parts.size > 0) return;
    on.scene.over = t;
    on.scene.end = t + tailOf(on.scene.steps);
    held.delete(key);
  };
  const lasting = (e: FightEvent): void => {
    const { t, unitId, targetId, sourceId, status, stacks } = e;
    if (e.type === 'statusApply' || e.type === 'modifierApply') {
      const piece = status ? `status ${status}` : e.stat ?? '';
      if (status) hold(e, `${targetId} ${piece}`, scripts.statuses[status], piece, sourceId!);
      if (t > 0 || here.has(`${unitId}/${sourceId}`)) hold(e, `${targetId}/${sourceId}`, scriptOf(sourceId!)?.lasting, piece, sourceId!);
    } else if (e.type === 'statusExpire') {
      const piece = `status ${status}`;
      if (stacks! > 0) held.get(`${unitId} ${piece}`)?.scene.stacks.push({ t, count: stacks! });
      else for (const key of [...held.keys()]) if (key.startsWith(`${unitId} ${piece}`) || key.startsWith(`${unitId}/`)) letGo(key, t, piece);
    } else if (e.type === 'modifierExpire') letGo(`${unitId}/${sourceId}`, t, e.stat ?? '');
    else if (e.type === 'death') for (const key of [...held.keys()]) if (key.startsWith(`${unitId} `) || key.startsWith(`${unitId}/`)) letGo(key, t);
  };

  // One arrow over each one strengthened or weakened by a skill, however many things it changed. What is
  // carried into the fight from the start is not shown.
  function arrows(): void {
    const seen = new Set<string>();
    for (const e of events) {
      // At the very first moment only what a skill cast then gave: the rest is carried into the fight.
      if (e.type !== 'modifierApply' || (e.t <= 0 && !events.some((c) =>
        c.type === 'cast' && c.t === e.t && c.unitId === e.unitId && c.skillId === e.sourceId))) continue;
      const key = `${e.t}/${e.targetId}/${e.sourceId}`;
      if (seen.has(key)) continue;
      seen.add(key);
      const up = sides.get(e.unitId!) === sides.get(e.targetId!);
      // It stands where the one it is over stood when it happened.
      const cell = at.get(e)!;
      const spot: Spot = { place: point(cell), unitId: e.targetId!, order: 0, cell };
      scenes.push({
        source: e.sourceId!, item: null, unitId: e.targetId!, side: sides.get(e.targetId!)!, impact: e.t, start: e.t,
        end: e.t + ARROW_MS, cut: null, color: colorOf(e.sourceId!), nature: null, from: spot.place, land: spot.place,
        spots: {
          caster: [spot], land: [spot], target: [spot], targets: [spot], cells: [spot], center: [spot],
          end: [spot], chain: [spot], hits: [spot],
        },
        cells: [], ripple: 0, windup: 1, flash: false, generic: 'buff', over: null, hits: [], stacks: [],
        steps: [{ p: up ? 'up' : 'down', on: 'target', at: 80, ms: ARROW_MS - 80 }],
      });
    }
  }

  for (let index = 0; index < events.length; index++) {
    const e = events[index];
    if (e.type === 'modifierApply') at.set(e, cells.get(e.targetId!)!);
    if (e.t !== now) {
      now = e.t;
      here = new Map();
      copies = new Map();
    }
    if (e.facing !== undefined && e.type !== 'autoCast') facings.set(e.unitId!, e.facing);
    sparks(e);
    lasting(e);
    if (e.type === 'damage') for (const area of areas.values()) if (area.unitId === e.unitId && area.source === e.sourceId && e.t <= area.over!) area.hits.push({ t: e.t, targetId: e.targetId! });
    switch (e.type) {
      case 'spawn':
        cells.set(e.unitId!, e.cell!);
        sides.set(e.unitId!, e.side!);
        break;
      case 'move':
        cells.set(e.unitId!, e.to!);
        break;
      case 'jump':
      case 'mobility': {
        const source = e.skillId ?? 'move';
        const hasCast = events.some((o) => o.t === e.t && o.type === 'cast' && o.unitId === e.unitId);
        cells.set(e.unitId!, e.to!);
        if (hasCast) break;
        const written = e.skillId ? stepsFor(scripts.skills[source], poseOf(source, e.unitId!, 9)) : null;
        here.set(`${e.unitId}/${source}`, make(e.unitId!, source, e.t, written ?? plain('move'), {
          from: e.from!, land: e.to!, generic: written ? null : 'move',
        }));
        acted.set(e.unitId!, e.t);
        break;
      }
      case 'basicAttack':
      case 'offHandAttack': {
        const apart = distance(cells.get(e.unitId!)!, cells.get(e.targetId!)!);
        const kind = apart <= 1 ? 'basic-melee' : 'basic-ranged';
        make(e.unitId!, 'basic', e.t, plain(kind), { targets: [e.targetId!], generic: kind });
        acted.set(e.unitId!, e.t);
        break;
      }
      case 'castStart': {
        const wait: Wait = {
          unitId: e.unitId!, side: sides.get(e.unitId!)!, start: e.t, impact: e.t + e.castMs!, end: e.t + e.castMs!,
          cells: e.cells!,
        };
        waits.push(wait);
        pending.set(e.unitId!, { wait, event: e });
        break;
      }
      case 'castInterrupted':
      case 'death': {
        const waited = pending.get(e.unitId!);
        if (!waited) break;
        // The wind-up is seen up to here and nothing after it.
        const { event, wait } = waited;
        const source = event.skillId!;
        const pose = poseOf(source, e.unitId!, 9);
        const script = scripts.skills[source];
        const steps = stepsFor(script, pose) ?? plain(genericKind(fight.looks[source], pose));
        make(e.unitId!, source, wait.impact, steps, { area: [], cut: e.t, wind: event.castMs! });
        wait.end = e.t;
        pending.delete(e.unitId!);
        break;
      }
      case 'cast':
        here.set(`${e.unitId}/${e.skillId}`, used(index, e, e.skillId!));
        acted.set(e.unitId!, e.t);
        break;
      case 'autoCast': {
        const scene = sent(index, e);
        if (e.reason !== 'copy') here.set(`${e.unitId}/${e.skillId}`, scene);
        break;
      }
      case 'heal':
      case 'shieldGain': {
        // What a unit walks into the fight already carrying is not an effect to watch.
        if (here.has(`${e.unitId}/${e.sourceId}`) || e.t <= 0) break;
        const kind = e.type === 'heal' ? 'heal' : 'shield';
        make(e.targetId!, e.sourceId!, e.t, plain(kind), {
          targets: [e.targetId!], generic: kind, color: colorOf(e.sourceId!, kind), wind: 0,
        });
        break;
      }
      case 'areaCreate': {
        const script = scriptOf(e.sourceId!);
        const steps = script?.area ?? scripts.generic['area'].area!;
        const stay = e.durationMs!;
        const before = areas.get(e.areaId!);
        // The same one again where its owner has gone: what goes along with the owner stays as it is.
        const along = before && steps.every((step) => step.follow);
        if (before && !along) before.end = Math.min(before.end, e.t);
        const scene = make(e.unitId!, e.sourceId!, e.t,
          along ? [] : steps.map((step) => ({ ...step, ms: stay - step.at + (Number(step['tail']) || 0) })), {
            area: e.cells!, generic: script?.area ? null : 'area', wind: 0,
          });
        if (along) break;
        scene.over = e.t + stay;
        areas.set(e.areaId!, scene);
        break;
      }
      case 'areaExpire': {
        const area = areas.get(e.areaId!);
        if (area) {
          area.over = Math.min(area.over!, e.t);
          area.end = Math.min(area.end, e.t + tailOf(area.steps));
        }
        break;
      }
    }
  }

  for (const { scene } of held.values()) scene.end = scene.over = Math.max(scene.start, events[events.length - 1].t);

  // What a use left behind that the log has no event of.
  for (const mark of marksOf(events, fight.looks)) {
    const steps = scriptOf(mark.skillId)?.lasting;
    if (!steps || mark.count === 0) continue;
    const scene = make(mark.unitId, mark.skillId, mark.from, steps, { targets: [mark.targetId], wind: 0 });
    scene.source = `mark of ${mark.skillId}`;
    scene.stacks.push({ t: mark.from, count: mark.count });
    scene.over = Math.max(scene.start, Math.min(mark.until, events[events.length - 1].t));
    scene.end = scene.over + tailOf(steps);
  }

  arrows();
  scenes.sort((a, b) => a.impact - b.impact);
  // No more than three flashes in any second, however many skills go off together.
  let lit = -Infinity;
  for (const scene of scenes) {
    if (!scene.steps.some((step) => step.p === 'flash')) continue;
    scene.flash = scene.impact - lit >= FLASH_GAP_MS;
    if (scene.flash) lit = scene.impact;
  }
  return { tints: scripts.tints, scenes, waits, whereIs };
}

const tailOf = (steps: readonly Step[]): number => Math.max(0, ...steps.map((step) => Number(step['tail']) || 0));

/** How much later than the step says a place is reached. */
export const delayOf = (scene: Pick<Scene, 'from'>, spot: Spot, step: Step): number =>
  spot.order * (step.stagger ?? 0) +
  Math.hypot(spot.place.x - scene.from.x, spot.place.z - scene.from.z) * (step.spread ?? 0);

/** The time of a moment of a script, the wind-up squeezed into the room there is. */
export const timeOf = (scene: Pick<Scene, 'impact' | 'windup'>, at: number): number =>
  scene.impact + (at < 0 ? at * scene.windup : at);

export type { Board };
