// One skill's effect at a time, over and over: for looking at how each skill is drawn.

import {
  afterNextRender, ChangeDetectionStrategy, Component, computed, ElementRef, OnDestroy, signal, viewChild,
} from '@angular/core';
import { problems, type Scripts } from '../replay/kit/script';
import type { Fight } from '../replay/types';
import type { EffectLooks } from '../scene/effects';
import type { Models } from '../scene/models';
import { FightStage, type Words } from '../scene/stage';
import { calmFirst, keepCalm } from '../ui/calm';
import { Clock } from '../ui/clock';
import { json } from '../ui/json';
import { loadTheme, themeId } from '../ui/theme';

interface Skill {
  id: string;
  name: string;
  classes: string[];
}

interface Demo {
  skillId: string;
  casterId: number;
  atMs: number;
  replay: Fight;
}

type Weapon = 'melee' | 'ranged';

/** One frame back or forward. */
const FRAME_MS = 1000 / 60;
/** Shown before the first thing drawn and after the last. */
const BEFORE_MS = 250;
const AFTER_MS = 250;

@Component({
  selector: 'app-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './effect-viewer.component.html',
  styleUrls: ['./app.component.css', './effect-viewer.component.css'],
  host: { '(window:keydown)': 'key($event)' },
})
export class EffectViewerComponent implements OnDestroy {
  private readonly board = viewChild.required<ElementRef<HTMLDivElement>>('board');
  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('canvas');

  readonly speeds = [0.25, 1] as const;
  readonly skills = signal<Skill[]>([]);
  private readonly scripted = signal<ReadonlySet<string>>(new Set());
  readonly search = signal('');
  readonly classFilter = signal('');
  readonly drawn = signal<'' | 'own' | 'generic'>('');
  readonly chosen = signal('');
  readonly weapon = signal<Weapon>('melee');
  readonly small = signal(false);
  readonly calm = signal(calmFirst());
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

  private readonly clock = new Clock();
  private stage: FightStage | null = null;
  private skillNames: Record<string, string> = {};
  /** The moment of the blow, which all times here are counted from. */
  private impact = 0;
  private frame = 0;
  private loads: Promise<void> = Promise.resolve();

  constructor() {
    afterNextRender(() => void this.begin());
  }

  private async begin(): Promise<void> {
    try {
      const theme = await loadTheme(themeId(location.search, ngDevMode !== false));
      const [models, looks, words, scripts, presets, skills] = await Promise.all([
        json<Models>('models.json'), json<EffectLooks>('effects.json'), json<Words>('words.json'),
        json<Scripts>('skill-scripts.json'), json<{ skillNames: Record<string, string> }>('/api/presets'),
        json<Skill[]>('/api/skill-demo'),
      ]);
      const wrong = problems(scripts);
      if (wrong.length > 0) throw new Error(`skill-scripts.json: ${wrong.join('; ')}`);
      this.skillNames = presets.skillNames;
      this.scripted.set(new Set(Object.keys(scripts.skills)));
      this.skills.set([...skills].sort((a, b) => a.name.localeCompare(b.name)));
      this.stage = new FightStage(
        this.canvas().nativeElement, this.board().nativeElement, theme, models, looks, words, scripts);
      this.stage.calm = this.calm();

      const asked = new URLSearchParams(location.search);
      this.weapon.set(asked.get('weapon') === 'ranged' ? 'ranged' : 'melee');
      this.small.set(asked.get('size') === 'small');
      const skill = skills.find((s) => s.id === asked.get('skill')) ?? this.skills()[0];
      await this.pick(skill.id);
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

  pick(id: string): Promise<void> {
    this.chosen.set(id);
    this.loading.set(true);
    this.problem.set(null);
    const next = this.loads.then(async () => {
      // Only the one asked for last is worth fetching.
      if (this.chosen() !== id) return;
      let demo: Demo;
      try {
        const answer = await json<Omit<Demo, 'replay'> & { replay: Fight }>(
          `/api/skill-demo/${encodeURIComponent(id)}?weapon=${this.weapon()}`);
        demo = answer;
      } catch (error) {
        // Some skills cannot be shown this way; say why and keep the page going.
        this.loading.set(false);
        this.problem.set(error instanceof Error ? error.message : String(error));
        return;
      }
      await this.stage!.show(demo.replay, this.skillNames);
      this.frameSkill(demo);
      this.loading.set(false);
    }).catch((error) => this.fail(error));
    this.loads = next;
    return next;
  }

  // Plays from just before the skill is first seen until it has faded.
  private frameSkill(demo: Demo): void {
    const scenes = this.stage!.scenesOf(demo.skillId)
      .filter((scene) => scene.unitId === demo.casterId && scene.impact >= demo.atMs && scene.impact < demo.atMs + 500);
    this.impact = demo.atMs;
    const start = Math.min(demo.atMs, ...scenes.map((s) => s.start)) - BEFORE_MS;
    const end = Math.max(demo.atMs + 600, ...scenes.map((s) => s.end)) + AFTER_MS;
    this.clock.start = start;
    this.clock.end = end;
    this.clock.seek(start);
    this.clock.playing = true;
    const used = [...new Set(scenes.flatMap((s) => s.steps.map((step) => step.p)))];
    const plain = scenes.find((s) => s.generic)?.generic;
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
      stage.resize();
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
    keepCalm(this.calm());
  }

  link(): string {
    const asked = new URLSearchParams({
      view: 'effects', skill: this.chosen(), weapon: this.weapon(), t: String(this.time().ms),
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
        if (skill !== this.chosen() || (weapon && weapon !== this.weapon())) {
          if (weapon) this.weapon.set(weapon);
          await this.pick(skill);
        }
        this.hold(ms);
      },
      problem: () => this.problem(),
      span: () => ({ start: this.clock.start - this.impact, end: this.clock.end - this.impact }),
    };
  }

  ngOnDestroy(): void {
    cancelAnimationFrame(this.frame);
    this.stage?.dispose();
  }
}
