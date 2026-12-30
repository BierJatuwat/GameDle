// How things of the game are drawn, as /api/looks tells it: one source for every page, and for both boards.
// Nothing here knows any thing of the game by name.

/** For a page that could not be told: it still draws, only plainly. */
export const NO_LOOKS = {
  enemies: {}, unknownEnemy: {}, groups: {}, companions: {}, weapons: {}, classes: {},
  friendlySkills: [], known: null, missing: [], problem: null,
};

/** What this page was last told; empty until loadLooks has answered. */
export let looks = NO_LOOKS;

export async function loadLooks(address = '/api/looks') {
  try {
    const answer = await fetch(address);
    looks = answer.ok ? { ...NO_LOOKS, ...(await answer.json()) } : NO_LOOKS;
  } catch {
    looks = NO_LOOKS;
  }
  return looks;
}

const own = (table, key) => (Object.hasOwn(table, key) ? table[key] : null);

/** An enemy's look; a fight kept from before may name one that is gone. */
export const enemyLook = (id, from = looks) => own(from.enemies, id)
  ?? { ...from.unknownEnemy, label: id, about: '', boss: false };

export const groupHint = (id, from = looks) => own(from.groups, id)?.hint ?? '';

/**
 * What a sample fight asks for that the game no longer has, in words; empty when it can be fought. A build of
 * the test builds is not looked into: the server answers for those.
 */
export function goneFrom(fight, known) {
  if (!known) return [];
  const gone = new Set();
  const need = (kind, label, id) => {
    if (typeof id === 'string' && id && !known[kind].includes(id)) gone.add(`${label} ${id}`);
  };
  const character = (build) => {
    need('weapons', 'อาวุธ', build?.weapon);
    need('companions', 'คู่หู', typeof build?.companion === 'string' ? build.companion : build?.companion?.type);
    for (const piece of Object.values(build?.equipment ?? {})) need('items', 'ไอเทม', piece?.item);
    for (const skill of build?.skills ?? []) need('skills', 'สกิล', skill?.skill);
  };
  need('groups', 'กลุ่มศัตรู', fight.preset);
  character(fight.custom);
  for (const member of fight.play?.party ?? []) character(member.custom);
  for (const encounter of fight.play?.draft?.encounters ?? []) {
    for (const wave of encounter.waves ?? []) {
      for (const entry of wave.enemies ?? []) need('enemies', 'ศัตรู', entry.enemy);
    }
  }
  return [...gone];
}
