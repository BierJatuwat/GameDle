// What a skill leaves on someone that the log has no event of: a mark that lasts a set time, and blows that
// grow on the same one. Read from the casts in the log and from what the fight's looks say of the skill
// (lastsMs, maxStacks); shared by the 2D board and the 3D one.

/** One entry a mark: on whom, by which skill, from when, until when, and how many layers it has. */
export function marksOf(events, looks) {
  const marks = [];
  const open = new Map();
  const close = (key, t) => {
    const mark = open.get(key);
    if (!mark) return;
    mark.until = Math.min(mark.until, t);
    open.delete(key);
  };
  const missed = new Set(events.filter((e) => e.type === 'miss').map((e) => `${e.t}/${e.unitId}/${e.sourceId}/${e.targetId}`));

  for (const e of events) {
    if (e.type === 'death') {
      for (const [key, mark] of [...open]) if (mark.targetId === e.unitId || mark.unitId === e.unitId) close(key, e.t);
      continue;
    }

    const look = e.type === 'cast' && e.targetId !== undefined && e.targetId !== null ? looks?.[e.skillId] : null;
    if (!look) continue;
    const growing = look.maxStacks > 0;
    if (!growing && !(look.lastsMs > 0)) continue;

    // A blow that grows counts every use, hit or not; a mark is left only by a use that lands.
    if (!growing && missed.has(`${e.t}/${e.unitId}/${e.skillId}/${e.targetId}`)) continue;

    const key = `${e.unitId}/${e.skillId}`;
    const before = open.get(key);
    const same = before !== undefined && before.targetId === e.targetId && before.until > e.t;
    const layers = same ? before.layers + 1 : 0;
    close(key, e.t);
    const mark = {
      unitId: e.unitId, targetId: e.targetId, skillId: e.skillId, growing,
      from: e.t, until: growing ? Infinity : e.t + look.lastsMs,
      layers, count: growing ? Math.min(layers, look.maxStacks) : 1,
    };
    open.set(key, mark);
    marks.push(mark);
  }

  return marks;
}
