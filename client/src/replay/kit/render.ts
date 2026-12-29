// Draws a plan at a moment. Nothing is kept from one call to the next: the same moment always asks for the
// same things in the same places.

import { CELL_MS, delayOf, timeOf, type Plan, type Scene } from './plan';
import type { Draw } from './draw';
import { part } from './math';
import { PIECES } from './pieces';

export interface Calm {
  /** Less shaking and flashing, for those who ask for it. */
  calm?: boolean;
  /** A small picture does not shake. */
  still?: boolean;
}

export function render(plan: Plan, t: number, draw: Draw, options: Calm = {}): void {
  const active = plan.scenes.filter((scene) => scene.start <= t && t < scene.end);
  for (const wait of plan.waits) {
    if (t < wait.start || t >= wait.end) continue;
    const coming = 0.45 + 0.55 * part(t, wait.start, wait.impact);
    for (const cell of wait.cells) draw.mark(cell, wait.side, coming);
  }
  lightCells(active, t, draw);
  active.forEach((scene) => {
    scene.steps.forEach((step, stepIndex) => {
      if (step.p === 'flash' && (!scene.flash || options.calm)) return;
      if (step.p === 'shake' && (options.calm || options.still)) return;
      const begin = timeOf(scene, step.at);
      // On whoever something is left on, for as long as it is.
      const dur = scene.stacks.length > 0 ? scene.end - begin : timeOf(scene, step.at + step.ms) - begin;
      // A wind-up that there was no room for is not drawn at all.
      if (dur <= 0) return;
      if (scene.cut !== null && (t >= scene.cut || step.at >= 0)) return;
      for (const [index, spot] of scene.spots[step.on].entries()) {
        const ms = t - begin - delayOf(scene, spot, step);
        if (ms < 0 || ms >= dur) continue;
        const extra: Record<string, number> = {};
        for (const [key, value] of Object.entries(step)) if (typeof value === 'number') extra[key] = value;
        PIECES[step.p](draw, {
          at: spot.unitId !== null && (step.follow || scene.stacks.length > 0) ? plan.whereIs(spot.unitId, t) : spot.place,
          from: spot.from ?? (step.on === 'target' || step.on === 'targets' || step.on === 'hits' ? scene.land : scene.from),
          to: scene.spots.end[0].place,
          mid: scene.spots.center[0].place,
          u: ms / dur, ms, dur,
          color: step.color ?? scene.color,
          nature: scene.nature,
          size: step.size ?? 1,
          count: step.count ?? 1,
          extra,
          seed: scene.unitId * 131 + stepIndex * 17 + index * 29 + (scene.impact % 997),
          unitId: spot.unitId,
          casterId: scene.unitId,
          nth: spot.order,
          of: scene.spots[step.on].length,
          tints: plan.tints,
          left: scene.over === null ? -1 : t - scene.over,
          stacks: scene.stacks.findLast((stack) => stack.t <= t)?.count ?? 1,
          hits: scene.hits,
          t,
          whereIs: plan.whereIs,
        });
      }
    });
  });
}

// Exactly the cells of the event light up, one after another from the caster. Where another skill has lit a
// cell since, the older light is turned down so that the two do not add up into a glare.
function lightCells(active: readonly Scene[], t: number, draw: Draw): void {
  const taken = new Map<string, number>();
  for (let i = active.length - 1; i >= 0; i--) {
    const scene = active[i];
    for (const spot of scene.cells) {
      const on = scene.impact + spot.order * scene.ripple;
      if (t < on || t >= on + CELL_MS || (scene.cut !== null && t >= scene.cut)) continue;
      const key = `${spot.cell!.col},${spot.cell!.row}`;
      const under = taken.get(key) ?? 0;
      taken.set(key, under + 1);
      draw.tile(spot.cell!, scene.color, 0.95 * (1 - part(t, on, on + CELL_MS)) * 0.5 ** under);
    }
  }
}
