// The bar of a running search (task 51): how long each colour is, and where the light stands. Nothing here
// counts anything itself; every number is one the server said.

/** One turn of the light is this many builds measured by the server. */
export const LAP = 100;
/** The light never turns faster than this, however fast the builds come, so that it does not flicker. */
export const FASTEST = LAP;
/** Without word for this long the server is taken to be out of reach. */
export const LOST_AFTER_MS = 10_000;

/** Parts of the whole bar, 0 to 1: together they are how far the run is. */
export interface Parts { filled: number; server: number; mine: number; team: number }

export function parts(done: number, total: number, server: number, mine = 0, team = 0): Parts {
  const filled = total > 0 ? Math.min(1, Math.max(0, done / total)) : 0;
  const all = server + mine + team;
  const of = (count: number): number => (all > 0 ? (filled * count) / all : 0);
  // Before anything is counted, what is filled is the server's: nobody else has been.
  return all > 0 ? { filled, server: of(server), mine: of(mine), team: of(team) } : { filled, server: filled, mine: 0, team: 0 };
}

export function percent(filled: number): string {
  return `${(Math.floor(filled * 1000) / 10).toFixed(1)}%`;
}

/** The count the light has got to, and how fast it goes on to the last one the server said. */
export interface Light { shown: number; target: number; perSecond: number }

/** A new count from the server: to be reached in about a second, and never passed. */
export function heard(light: Light | null, builds: number): Light {
  // The first word is where it starts; it does not run there from nothing.
  if (!light) return { shown: builds, target: builds, perSecond: 0 };
  const target = Math.max(light.target, builds);
  // Whole turns it is behind are left out: the place on the bar is the same.
  const behind = target - light.shown;
  const shown = behind > LAP ? light.shown + Math.floor((behind - 1) / LAP) * LAP : light.shown;
  return { shown, target, perSecond: Math.min(FASTEST, target - shown) };
}

export function advance(light: Light, ms: number): Light {
  return { ...light, shown: Math.min(light.target, light.shown + (light.perSecond * ms) / 1000) };
}

/** Where along the bar the light stands, 0 to 1. */
export function place(shown: number): number {
  return (shown % LAP) / LAP;
}
