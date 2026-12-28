// Turns the event log into what is on screen at a moment. No game rules live here: every value
// comes from an event.

export const MOVE_SHOW_MS = 350;

export function emptyState() {
  return { index: 0, units: new Map(), areas: new Map(), casts: new Map() };
}

export function apply(state, e) {
  const u = state.units.get(e.unitId);
  const target = state.units.get(e.targetId);
  switch (e.type) {
    case 'spawn':
      state.units.set(e.unitId, {
        id: e.unitId, side: e.side, name: e.name, cell: e.cell, hp: e.hp, maxHp: e.maxHp,
        shield: 0, statuses: new Map(), move: null, dead: false,
      });
      break;
    case 'move':
      u.move = { from: e.from, start: e.t, ms: e.durationMs };
      u.cell = e.to;
      break;
    case 'mobility':
      // How long the move is drawn is only for the eye; the rules moved the unit at once.
      u.move = { from: e.from, start: e.t, ms: MOVE_SHOW_MS, style: e.style };
      u.cell = e.to;
      break;
    case 'jump':
      // Drawn as a leap; the rules moved the unit at once.
      u.move = { from: e.from, start: e.t, ms: MOVE_SHOW_MS, style: 'leap' };
      u.cell = e.to;
      break;
    case 'damage':
      target.hp = e.hpLeft;
      target.shield = e.shieldLeft;
      break;
    case 'heal':
      target.hp = e.hp;
      break;
    case 'shieldGain':
      target.shield = e.shieldTotal;
      break;
    case 'shieldBreak':
      u.shield = e.shieldTotal;
      break;
    case 'statusApply':
      target.statuses.set(e.status, e.stacks);
      break;
    case 'statusExpire':
      if (e.stacks > 0) u.statuses.set(e.status, e.stacks);
      else u.statuses.delete(e.status);
      break;
    case 'castStart':
      state.casts.set(e.unitId, { skillId: e.skillId, cells: e.cells, start: e.t, ms: e.castMs });
      break;
    case 'cast':
    case 'castInterrupted':
      state.casts.delete(e.unitId);
      break;
    case 'areaCreate':
      state.areas.set(e.areaId, {
        cells: e.cells, end: e.t + e.durationMs, side: state.units.get(e.unitId)?.side,
      });
      break;
    case 'areaExpire':
      state.areas.delete(e.areaId);
      break;
    case 'death':
      u.dead = true;
      u.shield = 0;
      u.statuses.clear();
      break;
  }
}

/** Applies every not yet applied event up to and including time t. */
export function advance(state, events, t) {
  while (state.index < events.length && events[state.index].t <= t) {
    apply(state, events[state.index++]);
  }
  return state;
}

export function stateAt(events, t) {
  return advance(emptyState(), events, t);
}
