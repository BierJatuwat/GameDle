// Which item was behind something in the event log, for the page and for the 3D board alike. The log names an
// item "item:<id>" and a set "set:<id>", alone or before the skill it sent out: "item:<id>/<skill>".

const WORN = /^(item|set):/;

/** What an item does by itself, with no skill sent out. */
const DOES = new Set(['damage', 'miss', 'heal', 'shieldGain', 'statusApply', 'modifierApply']);

/** The item that made this happen, or null. What is carried into the fight from its start is no event to tell of. */
export function itemOf(e, fight) {
  if (e.type === 'autoCast') {
    return WORN.test(e.skillId) ? e.skillId.split('/')[0] : fight?.gear?.[e.unitId]?.copies?.[e.skillId] ?? null;
  }
  const source = e.sourceId;
  return e.t > 0 && DOES.has(e.type) && WORN.test(source ?? '') && !source.includes('/') ? source : null;
}

/** The most items named over one unit at a time. */
export const MOST_NAMED = 3;

/**
 * The items at work in these events, by the unit that wears them, the latest first. One that works again and
 * again is there once, with the last time it did.
 */
export function itemsAtWork(events, fight) {
  const byUnit = new Map();
  for (const e of events) {
    const item = itemOf(e, fight);
    if (!item) continue;
    if (!byUnit.has(e.unitId)) byUnit.set(e.unitId, new Map());
    const mine = byUnit.get(e.unitId);
    mine.delete(item);
    mine.set(item, e.t);
  }
  return [...byUnit].map(([unitId, items]) => ({
    unitId, items: [...items].reverse().slice(0, MOST_NAMED).map(([item, t]) => ({ item, t })),
  }));
}
