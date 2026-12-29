// Which floating windows are open, where they are and which is on top. Kept between visits when the
// browser allows it, and only in memory when it does not.

export type WindowId = 'status' | 'log';

export interface WindowState {
  open: boolean;
  x: number;
  y: number;
  z: number;
}

export interface Size {
  width: number;
  height: number;
}

/** Narrower than this, a window takes the whole screen and only one is open. */
export const NARROW = 700;
const KEY = 'hexbound-windows';

export class Windows {
  readonly all: Record<WindowId, WindowState> = {
    status: { open: false, x: 12, y: 12, z: 1 },
    log: { open: false, x: 340, y: 60, z: 2 },
  };

  constructor(private readonly store: () => Pick<Storage, 'getItem' | 'setItem'> | null) {
    try {
      const saved = JSON.parse(this.store()?.getItem(KEY) ?? 'null');
      for (const id of this.ids()) {
        const from = saved?.[id];
        for (const field of ['x', 'y', 'z'] as const) {
          if (Number.isFinite(from?.[field])) this.all[id][field] = from[field];
        }
        if (typeof from?.open === 'boolean') this.all[id].open = from.open;
      }
    } catch {
      // No storage, or something else under the name: the places above do.
    }
  }

  ids(): WindowId[] {
    return Object.keys(this.all) as WindowId[];
  }

  private save(): void {
    try {
      this.store()?.setItem(KEY, JSON.stringify(this.all));
    } catch {
      // Refused or full: the windows still work, they are just not remembered.
    }
  }

  /** The open window on top, if any. */
  top(): WindowId | null {
    return this.ids().filter((id) => this.all[id].open).sort((a, b) => this.all[b].z - this.all[a].z)[0] ?? null;
  }

  front(id: WindowId): void {
    if (this.top() === id) return;
    this.all[id].z = Math.max(...this.ids().map((other) => this.all[other].z)) + 1;
    this.save();
  }

  open(id: WindowId, screen: Size): void {
    if (screen.width < NARROW) {
      for (const other of this.ids()) this.all[other].open = false;
    }
    this.front(id);
    this.all[id].open = true;
    this.save();
  }

  close(id: WindowId): void {
    this.all[id].open = false;
    this.save();
  }

  /** Opens it, or closes it when it is already the one in front. */
  toggle(id: WindowId, screen: Size): void {
    if (this.all[id].open && this.top() === id) this.close(id);
    else this.open(id, screen);
  }

  move(id: WindowId, x: number, y: number, size: Size, screen: Size): void {
    Object.assign(this.all[id], keepOn(x, y, size, screen));
    this.save();
  }
}

/** The nearest place at which all of a window is on the screen. */
export function keepOn(x: number, y: number, size: Size, screen: Size): { x: number; y: number } {
  return {
    x: Math.round(Math.max(0, Math.min(x, screen.width - size.width))),
    y: Math.round(Math.max(0, Math.min(y, screen.height - size.height))),
  };
}

/** Keys typed into a field are text, not commands. */
export function typing(target: EventTarget | null): boolean {
  const element = target as { tagName?: string; type?: string; isContentEditable?: boolean } | null;
  if (element?.isContentEditable) return true;
  const tag = element?.tagName;
  if (tag === 'TEXTAREA' || tag === 'SELECT') return true;
  return tag === 'INPUT' && !['range', 'button', 'checkbox', 'radio'].includes(element!.type ?? 'text');
}
