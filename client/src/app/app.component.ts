import {
  afterNextRender, ChangeDetectionStrategy, Component, ElementRef, OnDestroy, signal, viewChild,
} from '@angular/core';
import { describe } from '../replay/describe';
import { problems, type Scripts } from '../replay/kit/script';
import { between } from '../replay/playback';
import type { Fight } from '../replay/types';
import type { EffectLooks } from '../scene/effects';
import type { Models } from '../scene/models';
import { FightStage, type Words } from '../scene/stage';
import { Clock, SPEEDS } from '../ui/clock';
import { requestOf, type FightChoice } from '../ui/fights';
import { FrameComponent } from '../ui/frame.component';
import { miniSupported, openMini } from '../ui/mini';
import { loadTheme, themeId } from '../ui/theme';
import { keepOn, typing, Windows, type WindowId } from '../ui/windows';

const json = async <T>(path: string, body?: unknown): Promise<T> => {
  const response = await fetch(path, body === undefined ? undefined : {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  });
  const answer = await response.json();
  if (!response.ok) throw new Error(answer.error ?? response.statusText);
  return answer as T;
};

function calmFirst(): boolean {
  try {
    const kept = window.localStorage.getItem('calm');
    if (kept !== null) return kept === '1';
  } catch {
    // Nothing kept.
  }
  return matchMedia('(prefers-reduced-motion: reduce)').matches;
}

interface Row {
  id: number;
  name: string;
  side: string;
  hp: string;
  shield: number;
  statuses: string;
  dead: boolean;
}

/** The small window is drawn no oftener than this. */
const MINI_FRAME_MS = 1000 / 30 - 2;
/** How often the text around the board is brought up to date. */
const TEXT_MS = 100;

@Component({
  selector: 'app-root',
  imports: [FrameComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './app.component.html',
  styleUrl: './app.component.css',
  host: {
    '(window:keydown)': 'key($event)',
    '(window:resize)': 'screenChanged()',
  },
})
export class AppComponent implements OnDestroy {
  private readonly board = viewChild.required<ElementRef<HTMLDivElement>>('board');
  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('canvas');

  readonly speeds = SPEEDS;
  readonly miniAvailable = miniSupported();
  readonly statsWanted = new URLSearchParams(location.search).get('stats') === '1';
  readonly windows = new Windows(() => window.localStorage);

  readonly problem = signal<string | null>(null);
  readonly loading = signal(true);
  readonly fights = signal<FightChoice[]>([]);
  readonly fightId = signal('duo');
  readonly variantId = signal('sword');
  readonly time = signal({ t: 0, start: 0, end: 1, playing: true, speed: 1 });
  readonly rows = signal<Row[]>([]);
  readonly lines = signal<string[]>([]);
  readonly stats = signal('');
  readonly inMini = signal(false);
  /** Less shaking and flashing; on from the start when the machine asks for less motion. */
  readonly calm = signal(calmFirst());
  /** Bumped whenever a window changes, so that the page looks at them again. */
  readonly layout = signal(0);

  private readonly clock = new Clock();
  private stage: FightStage | null = null;
  private fight: Fight | null = null;
  private words: Words | null = null;
  private skillNames: Record<string, string> = {};
  private mini: Window | null = null;
  private frame = 0;
  private drawn = 0;
  private told = 0;
  private frames: number[] = [];
  private loads: Promise<void> = Promise.resolve();
  private wanted = 0;

  constructor() {
    afterNextRender(() => void this.begin());
  }

  get variants() {
    return this.fights().find((f) => f.id === this.fightId())?.variants ?? null;
  }

  private async begin(): Promise<void> {
    try {
      const theme = await loadTheme(themeId(location.search, ngDevMode !== false));
      const [models, looks, words, scripts, presets, list] = await Promise.all([
        json<Models>('models.json'), json<EffectLooks>('effects.json'), json<Words>('words.json'),
        json<Scripts>('skill-scripts.json'),
        json<{ skillNames: Record<string, string> }>('/api/presets'), json<{ fights: FightChoice[] }>('fights.json'),
      ]);
      const wrong = problems(scripts);
      if (wrong.length > 0) throw new Error(`skill-scripts.json: ${wrong.join('; ')}`);
      this.words = words;
      this.skillNames = presets.skillNames;
      this.stage = new FightStage(
        this.canvas().nativeElement, this.board().nativeElement, theme, models, looks, words, scripts);
      this.stage.calm = this.calm();
      this.fights.set(list.fights);
      await this.load();
      this.screenChanged();
      this.schedule();
      if (this.statsWanted) this.expose();
    } catch (error) {
      this.fail(error);
    }
  }

  private fail(error: unknown): void {
    console.error(error);
    this.loading.set(false);
    this.problem.set(error instanceof Error ? error.message : String(error));
  }

  choose(fight: string): void {
    this.fightId.set(fight);
    void this.load().catch((error) => this.fail(error));
  }

  chooseVariant(variant: string): void {
    this.variantId.set(variant);
    void this.load().catch((error) => this.fail(error));
  }

  // One at a time, and only the latest asked for is put on the board.
  private load(): Promise<void> {
    const ticket = ++this.wanted;
    this.loading.set(true);
    const next = this.loads.catch(() => undefined).then(async () => {
      if (ticket !== this.wanted) return;
      const choice = this.fights().find((f) => f.id === this.fightId())!;
      const { replay } = await json<{ replay: Fight }>('/api/gm/play', requestOf(choice, this.variantId()));
      await this.stage!.show(replay, this.skillNames);
      this.fight = replay;
      this.clock.start = this.stage!.start;
      this.clock.end = this.stage!.end;
      this.clock.seek(this.clock.start);
      this.clock.playing = true;
      this.problem.set(null);
      this.loading.set(false);
      this.told = 0;
    });
    this.loads = next;
    return next;
  }

  private schedule(): void {
    const host = this.mini ?? window;
    this.frame = host.requestAnimationFrame(() => {
      this.step(performance.now());
      this.schedule();
    });
  }

  private step(now: number): void {
    const stage = this.stage;
    if (!stage || !this.fight) return;
    const t = this.clock.tick(now);
    if (this.mini && now - this.drawn < MINI_FRAME_MS) return;
    this.frames.push(now - this.drawn);
    this.drawn = now;
    const before = performance.now();
    stage.resize();
    stage.draw(t);
    const cost = performance.now() - before;
    if (now - this.told >= TEXT_MS) {
      this.told = now;
      this.tell(t, cost);
    }
  }

  private tell(t: number, cost: number): void {
    const { clock } = this;
    this.time.set({ t, start: clock.start, end: clock.end, playing: clock.playing, speed: clock.speed });
    if (this.windows.all.status.open) this.rows.set(this.statusRows(t));
    if (this.windows.all.log.open) this.lines.set(this.logLines(t));
    if (this.statsWanted) {
      const recent = this.frames.splice(0).filter((ms) => ms < 1000);
      const mean = recent.reduce((sum, ms) => sum + ms, 0) / Math.max(1, recent.length);
      const counts = this.stage!.counts();
      const memory = (performance as unknown as { memory?: { usedJSHeapSize: number } }).memory;
      this.stats.set(
        `${Math.round(1000 / Math.max(1, mean))} fps · วาด ${cost.toFixed(1)} ms · draw call ${counts.drawCalls} · ` +
        `mesh ${counts.meshes} · material ${counts.materials} · texture ${counts.textures}` +
        (memory ? ` · JS ${Math.round(memory.usedJSHeapSize / 1048576)} MB` : ''));
    }
  }

  private unitName(id: number): string {
    const look = this.fight?.units[id];
    const side = look?.kind === 'enemy' ? 'ศัตรู ' : '';
    return `${side}${look?.class ?? look?.ref ?? '?'} #${id}`;
  }

  private statusRows(t: number): Row[] {
    const state = this.stage!.state(t)!;
    const words = this.words!.statuses;
    return [...state.units.values()].map((unit) => ({
      id: unit.id, name: this.unitName(unit.id), side: unit.side, hp: `${Math.max(0, unit.hp)}/${unit.maxHp}`,
      shield: unit.shield, dead: unit.dead,
      statuses: [...unit.statuses].map(([s, n]) => (words[s] ?? s) + (n > 1 ? `×${n}` : '')).join(', '),
    }));
  }

  private logLines(t: number): string[] {
    const names = {
      unit: (id: number) => this.unitName(id),
      source: (id: string) => this.words!.sources[id] ?? this.stage!.nameOf(id),
      status: (id: string) => this.words!.statuses[id] ?? id,
    };
    const lines: string[] = [];
    const events = between(this.fight!.events, -1, t);
    // Newest first, so that what just happened is in view without scrolling.
    for (let i = events.length - 1; i >= 0 && lines.length < 60; i--) {
      const line = describe(events[i], names);
      if (line) lines.push(`${(events[i].t / 1000).toFixed(1)}  ${line}`);
    }
    return lines;
  }

  toggleCalm(): void {
    this.calm.update((on) => !on);
    if (this.stage) this.stage.calm = this.calm();
    try {
      window.localStorage.setItem('calm', this.calm() ? '1' : '0');
    } catch {
      // Not kept; it still works until the page is closed.
    }
  }

  playPause(): void {
    this.clock.toggle();
    this.told = 0;
  }

  seek(t: number): void {
    this.clock.seek(t);
    this.told = 0;
  }

  speed(value: number): void {
    this.clock.speed = value;
    this.told = 0;
  }

  private screen() {
    return { width: window.innerWidth, height: window.innerHeight };
  }

  private changed(): void {
    this.layout.update((n) => n + 1);
    this.told = 0;
  }

  toggle(id: WindowId): void {
    this.windows.toggle(id, this.screen());
    this.changed();
  }

  front(id: WindowId): void {
    this.windows.front(id);
    this.changed();
  }

  close(id: WindowId): void {
    this.windows.close(id);
    this.changed();
    // Back to the button that opens it, so that the keyboard is not left nowhere.
    document.getElementById(`open-${id}`)?.focus();
  }

  moved(id: WindowId, to: { x: number; y: number; width: number; height: number }): void {
    this.windows.move(id, to.x, to.y, to, this.screen());
    this.changed();
  }

  screenChanged(): void {
    // A smaller screen pulls windows back onto it.
    for (const id of this.windows.ids()) {
      const state = this.windows.all[id];
      Object.assign(state, keepOn(state.x, state.y, { width: 320, height: 160 }, this.screen()));
    }
    this.changed();
  }

  key(event: KeyboardEvent): void {
    if (event.ctrlKey || event.metaKey || event.altKey || typing(event.target)) return;
    const top = this.windows.top();
    if (event.code === 'KeyS') this.toggle('status');
    else if (event.code === 'KeyL') this.toggle('log');
    else if (event.code === 'Escape' && top) this.close(top);
    else if (event.code === 'Space' && (event.target as HTMLElement).tagName !== 'BUTTON') this.playPause();
    else return;
    event.preventDefault();
  }

  async openSmall(): Promise<void> {
    const host = window;
    try {
      const small = await openMini(this.board().nativeElement, this.stage!.shape, () => {
        small.cancelAnimationFrame(this.frame);
        this.mini = null;
        this.inMini.set(false);
        this.schedule();
      });
      host.cancelAnimationFrame(this.frame);
      this.mini = small;
      this.inMini.set(true);
      this.schedule();
    } catch (error) {
      this.fail(error);
    }
  }

  // For the automated checks, with ?stats=1.
  private expose(): void {
    (window as unknown as { hexbound: unknown }).hexbound = {
      counts: () => this.stage!.counts(),
      time: () => this.clock.t,
      events: () => this.fight!.events,
      cells: () => this.stage!.cellsOnScreen(),
      seek: (t: number) => {
        this.clock.playing = false;
        this.seek(t);
      },
      load: async (fight: string, variant = 'sword') => {
        this.fightId.set(fight);
        this.variantId.set(variant);
        await this.load();
      },
    };
  }

  ngOnDestroy(): void {
    (this.mini ?? window).cancelAnimationFrame(this.frame);
    this.mini?.close();
    this.stage?.dispose();
  }
}
