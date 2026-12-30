// One skill's or one item's effect at a time, over and over: for looking at how each is drawn.

import {
  afterNextRender, ChangeDetectionStrategy, Component, computed, ElementRef, OnDestroy, signal, viewChild,
} from '@angular/core';
import type { Fight } from '../replay/types';
import { createBoard, type Board } from '../ui/board';
import { calmFirst } from '../ui/calm';
import { Clock } from '../ui/clock';
import { json } from '../ui/json';
import { choiceFirst, type Choice } from '../ui/quality';
import { dress, loadTheme, themeId } from '../ui/theme';

interface Skill {
  id: string;
  name: string;
  classes: string[];
}

interface Item {
  id: string;
  name: string;
  /** Why there is nothing to see of it. */
  problem: string | null;
}

interface Demo {
  /** What the log has it under. */
  source: string;
  casterId: number;
  atMs: number;
  replay: Fight;
}

type Weapon = 'melee' | 'ranged';
type Tab = 'skill' | 'item';

/** One frame back or forward. */
const FRAME_MS = 1000 / 60;
/** Shown before the first thing drawn and after the last. */
const BEFORE_MS = 250;
const AFTER_MS = 250;

@Component({
  selector: 'app-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './effect-viewer.component.html',
  styleUrl: './effect-viewer.component.css',
  host: { '(window:keydown)': 'key($event)' },
})
export class EffectViewerComponent implements OnDestroy {
  private readonly box = viewChild.required<ElementRef<HTMLDivElement>>('board');

  readonly speeds = [0.25, 1] as const;
  readonly tab = signal<Tab>('skill');
  readonly skills = signal<Skill[]>([]);
  private readonly items = signal<Item[]>([]);
  private readonly scripted = signal<ReadonlySet<string>>(new Set());
  readonly search = signal('');
  readonly classFilter = signal('');
  readonly drawn = signal<'' | 'own' | 'generic'>('');
  readonly chosen = signal('');
  readonly weapon = signal<Weapon>('melee');
  readonly small = signal(false);
  readonly calm = signal(calmFirst());
  readonly qualities: { id: Choice; name: string }[] = [
    { id: 'auto', name: 'ภาพ: อัตโนมัติ' }, { id: 'high', name: 'ภาพ: สูง' }, { id: 'medium', name: 'ภาพ: กลาง' },
    { id: 'low', name: 'ภาพ: ประหยัด' },
  ];
  readonly quality = signal<Choice>(choiceFirst());
  readonly time = signal({ ms: 0, start: 0, end: 1, playing: true, speed: 1 });
  readonly pieces = signal('');
  readonly problem = signal<string | null>(null);
  readonly loading = signal(true);

  readonly classes = computed(() => [...new Set(this.skills().flatMap((s) => s.classes))].sort());
  private readonly inClass = computed(() => this.skills().filter((s) =>
    (!this.classFilter() || s.classes.includes(this.classFilter())) &&
    `${s.name} ${s.id}`.toLowerCase().includes(this.search().toLowerCase())));
  readonly counts = computed(() => {
    const own = this.inClass().filter((s) => this.scripted().has(s.id)).length;
    return { own, generic: this.inClass().length - own };
  });
  readonly listed = computed(() => this.inClass()
    .filter((s) => !this.drawn() || this.scripted().has(s.id) === (this.drawn() === 'own'))
    .map((s) => ({ ...s, own: this.scripted().has(s.id) })));

  private readonly found = computed(() => this.items().filter((i) =>
    `${i.name} ${i.id}`.toLowerCase().includes(this.search().toLowerCase())));
  readonly seen = computed(() => this.found().filter((i) => !i.problem));
  readonly unseen = computed(() => this.found().filter((i) => i.problem));

  private readonly clock = new Clock();
  private stage: Board | null = null;
  private skillNames: Record<string, string> = {};
  /** The moment of the blow, which all times here are counted from. */
  private impact = 0;
  private frame = 0;
  private loads: Promise<void> = Promise.resolve();

  constructor() {
    // The same ground, words and buttons as every other page.
    const link = document.createElement('link');
    link.rel = 'stylesheet';
    link.href = '/style.css';
    document.head.append(link);
    afterNextRender(() => void this.begin());
  }

  private async begin(): Promise<void> {
    try {
      const theme = themeId(location.search, ngDevMode !== false);
      const base = document.baseURI;
      dress(document.documentElement, await loadTheme(theme, base));
      const [stage, presets, skills, items] = await Promise.all([
        createBoard(this.box().nativeElement, { base, theme }),
        json<{ skillNames: Record<string, string> }>('/api/presets'), json<Skill[]>('/api/skill-demo'),
        json<Item[]>('/api/item-demo'),
      ]);
      this.stage = stage;
      this.skillNames = presets.skillNames;
      this.scripted.set(new Set(stage.scripted));
      this.skills.set([...skills].sort((a, b) => a.name.localeCompare(b.name)));
      this.items.set([...items].sort((a, b) => a.name.localeCompare(b.name, 'th')));

      const asked = new URLSearchParams(location.search);
      this.weapon.set(asked.get('weapon') === 'ranged' ? 'ranged' : 'melee');
      this.small.set(asked.get('size') === 'small');
      const item = items.find((i) => i.id === asked.get('item'));
      if (item || asked.get('tab') === 'item') this.tab.set('item');
      await this.pick(this.tab() === 'item' ? (item ?? this.seen()[0]).id
        : (skills.find((s) => s.id === asked.get('skill')) ?? this.skills()[0]).id);
      if (asked.has('t')) this.hold(Number(asked.get('t')));
      this.schedule();
      this.expose();
    } catch (error) {
      this.fail(error);
    }
  }

  private fail(error: unknown): void {
    console.error(error);
    this.loading.set(false);
    this.problem.set(error instanceof Error ? error.message : String(error));
  }

  show(tab: Tab): void {
    if (tab === this.tab()) return;
    this.tab.set(tab);
    this.search.set('');
    void this.pick(tab === 'item' ? this.seen()[0].id : this.skills()[0].id);
  }

  private demo(id: string): Promise<Demo> {
    return this.tab() === 'item'
      ? json<Demo>(`/api/item-demo/${encodeURIComponent(id)}`)
      : json<Omit<Demo, 'source'>>(`/api/skill-demo/${encodeURIComponent(id)}?weapon=${this.weapon()}`)
        .then((demo) => ({ ...demo, source: id }));
  }

  pick(id: string): Promise<void> {
    this.chosen.set(id);
    this.loading.set(true);
    this.problem.set(null);
    const next = this.loads.then(async () => {
      // Only the one asked for last is worth fetching.
      if (this.chosen() !== id) return;
      let demo: Demo;
      try {
        demo = await this.demo(id);
      } catch (error) {
        // Some cannot be shown this way; say why and keep the page going.
        if (this.chosen() !== id) return;
        this.pieces.set('');
        this.loading.set(false);
        this.problem.set(error instanceof Error ? error.message : String(error));
        return;
      }
      if (this.chosen() !== id) return;
      await this.stage!.show(demo.replay, this.skillNames);
      this.frameSkill(demo);
      this.loading.set(false);
    }).catch((error) => this.fail(error));
    this.loads = next;
    return next;
  }

  // Plays from just before the skill is first seen until it has faded.
  private frameSkill(demo: Demo): void {
    const scenes = this.stage!.scenesOf(demo.source)
      .filter((scene) => scene.unitId === demo.casterId && scene.impact >= demo.atMs && scene.impact < demo.atMs + 500);
    this.impact = demo.atMs;
    const start = Math.min(demo.atMs, ...scenes.map((s) => s.start)) - BEFORE_MS;
    const end = Math.max(demo.atMs + 600, ...scenes.map((s) => s.end)) + AFTER_MS;
    this.clock.start = start;
    this.clock.end = end;
    this.clock.seek(start);
    this.clock.playing = true;
    const used = [...new Set(scenes.flatMap((s) => s.steps.map((step) => step.p)))];
    // What it does to someone's numbers has a plain sign beside whatever is drawn of its own.
    const own = scenes.some((s) => !s.generic && s.steps.some((step) => step.p !== 'glint'));
    const plain = own ? undefined : scenes.find((s) => s.generic)?.generic;
    this.pieces.set((plain ? `สคริปต์ทั่วไป (${plain}): ` : 'สคริปต์เฉพาะ: ') + used.join(', '));
  }

  private schedule(): void {
    this.frame = requestAnimationFrame((now) => {
      const stage = this.stage!;
      let t = this.clock.tick(now);
      if (this.clock.playing === false && this.looping) {
        this.clock.seek(this.clock.start);
        this.clock.playing = true;
        t = this.clock.t;
      }
      if (!this.loading() && !this.problem()) stage.draw(t);
      this.tell();
      this.schedule();
    });
  }

  private looping = true;

  private tell(): void {
    const { clock, impact } = this;
    this.time.set({
      ms: Math.round(clock.t - impact), start: Math.round(clock.start - impact), end: Math.round(clock.end - impact),
      playing: clock.playing, speed: clock.speed,
    });
  }

  /** Stands still at a moment, counted from the blow. */
  hold(ms: number): void {
    this.looping = false;
    this.clock.playing = false;
    this.clock.seek(this.impact + ms);
  }

  playPause(): void {
    this.looping = !this.looping || !this.clock.playing;
    this.clock.playing = this.looping;
  }

  stepFrame(direction: 1 | -1): void {
    this.hold(this.clock.t - this.impact + direction * FRAME_MS);
  }

  speed(value: number): void {
    this.clock.speed = value;
  }

  choose(weapon: Weapon): void {
    this.weapon.set(weapon);
    void this.pick(this.chosen());
  }

  toggleCalm(): void {
    this.calm.update((on) => !on);
    this.stage!.calm = this.calm();
  }

  chooseQuality(choice: Choice): void {
    this.quality.set(choice);
    this.stage!.quality = choice;
  }

  link(): string {
    const asked = new URLSearchParams({
      view: 'effects',
      ...(this.tab() === 'item' ? { item: this.chosen() } : { skill: this.chosen(), weapon: this.weapon() }),
      t: String(this.time().ms),
      ...(this.small() ? { size: 'small' } : {}),
    });
    return `${location.origin}${location.pathname}?${asked}`;
  }

  copyLink(): void {
    void navigator.clipboard.writeText(this.link());
  }

  key(event: KeyboardEvent): void {
    const target = event.target as HTMLElement;
    if (event.ctrlKey || event.metaKey || event.altKey || /INPUT|SELECT|BUTTON/.test(target.tagName)) return;
    if (event.code === 'Space') this.playPause();
    else if (event.code === 'ArrowLeft') this.stepFrame(-1);
    else if (event.code === 'ArrowRight') this.stepFrame(1);
    else return;
    event.preventDefault();
  }

  // For capturing pictures: seek(skill, ms) stands still at that moment of that skill.
  private expose(): void {
    (window as unknown as { hexbound: unknown }).hexbound = {
      seek: async (skill: string, ms: number, weapon?: Weapon) => {
        if (this.tab() !== 'skill' || skill !== this.chosen() || (weapon && weapon !== this.weapon())) {
          this.tab.set('skill');
          if (weapon) this.weapon.set(weapon);
          await this.pick(skill);
        }
        this.hold(ms);
      },
      seekItem: async (item: string, ms: number) => {
        if (this.tab() !== 'item' || item !== this.chosen()) {
          this.tab.set('item');
          await this.pick(item);
        }
        this.hold(ms);
      },
      counts: () => this.stage!.counts(),
      problem: () => this.problem(),
      span: () => ({ start: this.clock.start - this.impact, end: this.clock.end - this.impact }),
    };
  }

  ngOnDestroy(): void {
    cancelAnimationFrame(this.frame);
    this.stage?.dispose();
  }
}
