// What a skill or damage source is called in a fight, for the page and for the 3D board alike. A skill can
// go by another name with another weapon, so the name depends on who used it.

const PLAIN = { basic: 'โจมตีปกติ', freeAttack: 'Free Attack', empowered: 'Empowered' };

/**
 * `name(id, unitId)` is what it is called when that unit uses it. Without a unit, for a table over the whole
 * party, it is every name it went by.
 */
export function namer(fight, skillNames) {
  const byUnit = fight?.formNamesByUnit;
  // A fight kept from before names went by unit has one for each skill.
  const plain = (id) => PLAIN[id] ?? skillNames[id] ?? id;
  const shared = (id) => PLAIN[id] ?? fight?.formNames?.[id] ?? skillNames[id] ?? id;
  const one = (id, unitId) => {
    if (!byUnit) return shared(id);
    if (unitId !== undefined) return byUnit[unitId]?.[id] ?? plain(id);
    const users = Object.keys(fight.looks?.[id]?.poses ?? {});
    return users.length ? [...new Set(users.map((user) => byUnit[user]?.[id] ?? plain(id)))].join(' / ') : shared(id);
  };
  // A skill an item casts is logged as "item:<id>/<skill>", so both are named.
  return (id, unitId) => (id?.includes('/') ? id.split('/').map((part) => one(part, unitId)).join(' → ') : one(id, unitId));
}
