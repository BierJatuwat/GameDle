// Which colour a series of a graph has (task 48). This is the one place that says so. A colour belongs to the
// thing, never to its place in an order: a line of one class has the colour data/definitions/looks gives that
// class, and anything else is given the next free one and keeps it. There are eight and no more.

export const SLOTS = 8;

export class ColourBook {
  private readonly held = new Map<string, number>();

  /** `fixed`: the slot (1 to 8) of each thing that has one of its own. Null is no colour: it is drawn grey. */
  slots(picks: readonly string[], fixed: ReadonlyMap<string, number>): Map<string, number | null> {
    const taken = new Set<number>();
    const given = new Map<string, number | null>();
    const give = (id: string, slot: number) => {
      taken.add(slot);
      given.set(id, slot);
      this.held.set(id, slot);
    };
    const free = (slot: number | undefined): slot is number => slot !== undefined && !taken.has(slot);

    for (const id of picks) if (free(fixed.get(id))) give(id, fixed.get(id)!);
    for (const id of picks) if (!given.has(id) && free(this.held.get(id))) give(id, this.held.get(id)!);
    // The slots no one owns come first; one that a thing not shown owns is lent after those.
    const owned = new Set(fixed.values());
    const all = Array.from({ length: SLOTS }, (_, i) => i + 1);
    const order = [...all.filter((s) => !owned.has(s)), ...all.filter((s) => owned.has(s))];
    for (const id of picks) {
      if (given.has(id)) continue;
      const slot = order.find(free);
      if (slot === undefined) given.set(id, null);
      else give(id, slot);
    }
    return given;
  }
}

/** The variable of style.css that holds a slot's colour. */
export const seriesColour = (slot: number | null | undefined) => (slot ? `chart-${slot}` : 'chart-rest');
