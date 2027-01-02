// One build, in a window over the dashboard (task 52): what it is, what it measured, and what it does against
// enemies chosen here. The server works everything out; this only shows it.

import { HelpTipComponent } from './help-tip.component';
import {
  ChangeDetectionStrategy, Component, computed, effect, ElementRef, input, OnDestroy, output, signal, viewChild,
} from '@angular/core';
import { PreviewDirective } from './preview.directive';
import type { detail } from './model';
import { removalRows } from './model';
import type { Results } from './types';

export type Detail = NonNullable<ReturnType<typeof detail>>;

interface Part { label: string; amount: number }
interface Source { key: string; value: number; parts: Part[]; fight: string[] }
interface Rank { rank: number; cost: number }
interface Skill { id: string; level: number; bonus?: number; capacity: { chosen: number; ranks: Rank[] } }
interface Piece { key: string; item: string; name: string; tier: number; base: { text: string }[]; rows: { text: string }[]; powers: string[] }
interface Report {
  weapon?: string | null;
  values: Source[];
  skills: Skill[];
  capacity: { used: number; pool: number };
  equipment: { pieces: Piece[]; problems: { key: string; message: string }[] };
  errors: { message: string }[];
}
interface Build {
  loadout?: string[];
  spentPoints?: { skill: string; points: number }[];
  startCell?: { col: number; row: number };
  companion?: { type: string; skills: string[]; startCell?: unknown };
}
interface EditorData {
  skills: { id: string; name: string; passive: boolean }[];
  equipment: { positions: { key: string; name: string }[] };
}
interface LabData {
  presets: { id: string; count: number; enemies: { id: string; count: number; weight: number }[] }[];
  enemies: { id: string; hp: number; atk: number; armor: number; magicResist: number; evasionBp: number; range: number; skills: string[] }[];
  companions: { id: string; skills: { id: string; name: string }[] }[];
  companionSkills: number;
  most: number;
  maxStage: number;
}
interface Job { id: string; status: string; done: number; total: number; message?: string; rows: { group: string; stage: number; clearMs?: number }[] }
interface Enemy { enemy: string; count: number }

const VALUES: Record<string, string> = {
  maxHp: 'HP', pAtk: 'P.atk', mAtk: 'M.atk', armor: 'เกราะ', magicResist: 'ต้านเวท', evasionBp: 'หลบ',
  accuracyBp: 'แม่น', critChanceBp: 'คริ', attackIntervalMs: 'ช่วงตี', moveMsPerHex: 'เดินต่อช่อง',
};
const STATUS: Record<string, string> = {
  running: 'กำลังวัด', done: 'เสร็จ', cancelled: 'ยกเลิกแล้ว', timeout: 'เกินเวลาที่ให้ ได้เท่าที่วัดทัน', failed: 'ไม่สำเร็จ',
};
const POLL_MS = 1000;

async function ask<T>(path: string, body?: string): Promise<T> {
  const response = await fetch(path, body === undefined
    ? undefined : { method: 'POST', headers: { 'Content-Type': 'application/json' }, body });
  const answer = await response.json().catch(() => null);
  if (!response.ok) throw new Error(answer?.error ?? `${response.status} ${response.statusText}`);
  return answer as T;
}

/** A value as the pages write it: hundredths of a percent, times, or the number itself. */
export function shownValue(key: string, value: number): string {
  if (key.endsWith('Bp')) return `${value / 100}%`;
  if (key.endsWith('Ms') || key === 'moveMsPerHex') return `${value / 1000} วิ`;
  return String(value);
}

/** The enemies of a preset as counts: as written, or for one that draws by weight, shared out by weight. */
export function counted(preset: LabData['presets'][number]): Enemy[] {
  if (preset.enemies.every((e) => e.count > 0)) return preset.enemies.map((e) => ({ enemy: e.id, count: e.count }));
  const total = preset.enemies.reduce((sum, e) => sum + e.weight, 0);
  let left = preset.count;
  return preset.enemies.map((e, i) => {
    const count = i === preset.enemies.length - 1 ? left : Math.min(left, Math.round((preset.count * e.weight) / total));
    left -= count;
    return { enemy: e.id, count };
  }).filter((e) => e.count > 0);
}

@Component({
  selector: 'app-build-modal',
  imports: [HelpTipComponent, PreviewDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './build-modal.component.html',
  styleUrl: './build-modal.component.css',
})
export class BuildModalComponent implements OnDestroy {
  readonly detail = input.required<Detail>();
  readonly results = input.required<Results>();
  readonly run = input.required<string>();
  readonly preset = input.required<string>();
  readonly stale = input(false);
  readonly names = input.required<(kind: string, id: string) => string>();
  readonly closed = output<void>();

  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('window');

  readonly build = signal<Build | null>(null);
  readonly report = signal<Report | null>(null);
  readonly editor = signal<EditorData | null>(null);
  readonly lab = signal<LabData | null>(null);
  readonly said = signal('');
  readonly code = signal('');

  /** The preset the group started from, or "" for one made here. */
  readonly group = signal('');
  readonly enemies = signal<Enemy[]>([]);
  readonly changed = signal(false);
  readonly companion = signal('');
  readonly petSkills = signal<string[]>([]);
  readonly stage = signal(1);
  readonly seed = signal(1);
  readonly job = signal<Job | null>(null);
  /** Whether the group measured was one of enemies chosen here. */
  readonly ownGroup = signal(false);

  private timer: ReturnType<typeof setInterval> | undefined;
  private opened = '';
  private text = '';

  readonly VALUES = VALUES;
  readonly STATUS = STATUS;
  readonly shown = shownValue;

  readonly values = computed(() => (this.report()?.values ?? []).filter((v) => VALUES[v.key]));
  readonly removals = computed(() => removalRows(this.detail().champion));
  readonly custom = computed(() => this.group() === '' || this.changed());
  readonly total = computed(() => this.enemies().reduce((sum, e) => sum + e.count, 0));
  readonly petChoices = computed(() => this.lab()?.companions.find((c) => c.id === this.companion())?.skills ?? []);

  readonly skills = computed(() => {
    const report = this.report();
    const build = this.build();
    const data = this.editor();
    if (!report || !build || !data) return { queue: [], passive: [] };
    const named = (id: string) => data.skills.find((s) => s.id === id);
    const row = (s: Skill) => ({
      id: s.id,
      name: named(s.id)?.name ?? s.id,
      level: s.level + (s.bonus ?? 0),
      points: (build.spentPoints ?? []).filter((p) => p.skill === s.id).reduce((sum, p) => sum + p.points, 0),
      rank: s.capacity.chosen,
      cost: (s.capacity.ranks[s.capacity.chosen] ?? s.capacity.ranks[0])?.cost ?? 0,
    });
    const find = (id: string) => report.skills.find((s) => s.id === id);
    return {
      queue: (build.loadout ?? []).flatMap((id) => (find(id) ? [row(find(id)!)] : [])),
      passive: report.skills.filter((s) => s.level + (s.bonus ?? 0) > 0 && named(s.id)?.passive).map(row),
    };
  });

  readonly pieces = computed(() => {
    const positions = this.editor()?.equipment.positions ?? [];
    return (this.report()?.equipment.pieces ?? []).map((p) => ({
      ...p, where: positions.find((x) => x.key === p.key)?.name ?? p.key,
    }));
  });

  constructor() {
    effect(() => {
      const key = `${this.run()} ${this.detail().card.name} ${this.detail().companion}`;
      if (key === this.opened) return;
      this.opened = key;
      void this.open();
    });
    effect(() => {
      const dialog = this.dialog().nativeElement;
      if (!dialog.open) dialog.showModal();
    });
  }

  ngOnDestroy(): void {
    clearInterval(this.timer);
    this.cancel();
  }

  name(kind: string, id: string): string {
    return this.names()(kind, id);
  }

  removed(kind: string, id: string): string {
    if (kind === 'item') return this.name('item', id);
    if (kind === 'skill') return this.name('skill', id);
    if (kind === 'passives') return `สกิลติดตัวของ ${this.name('class', id)}`;
    return `คู่หู ${id}`;
  }

  link(page: 'index.html' | 'editor.html', stage?: number): string {
    const asked = new URLSearchParams({ run: this.run(), build: this.detail().card.name, companion: this.detail().companion });
    if (stage !== undefined) {
      asked.set('stage', String(stage));
      asked.set('preset', this.preset());
      asked.set('seed', String(this.results().finalFightSeed));
    }
    return `/${page}?${asked}`;
  }

  stats(stats: Record<string, number>): string {
    return Object.entries(stats).filter(([, v]) => v > 0).map(([k, v]) => `${k.toUpperCase()} ${v}`).join(' · ');
  }

  enemy(id: string): string {
    const e = this.lab()?.enemies.find((x) => x.id === id);
    if (!e) return '';
    return [`HP ${e.hp}`, `ตี ${e.atk}`, `เกราะ ${e.armor}`, `ต้านเวท ${e.magicResist}`,
      e.evasionBp ? `หลบ ${e.evasionBp / 100}%` : '', e.range > 1 ? `ระยะ ${e.range}` : 'ประชิด', ...e.skills]
      .filter((s) => s).join(' · ');
  }

  async copyCode(): Promise<void> {
    try {
      const { code } = await ask<{ code: string }>('/api/build-code/make', `{"build":${this.text}}`);
      this.code.set(code);
      const copied = await navigator.clipboard?.writeText(code).then(() => true, () => false);
      this.said.set(copied ? 'คัดลอกโค้ดแล้ว' : 'กดคัดลอกจากช่องเอง');
    } catch (error) {
      this.said.set((error as Error).message);
    }
  }

  choose(event: Event): void {
    const id = (event.target as HTMLSelectElement).value;
    this.group.set(id);
    this.changed.set(false);
    const preset = this.lab()?.presets.find((p) => p.id === id);
    if (preset) this.enemies.set(counted(preset));
  }

  setEnemy(at: number, change: Partial<Enemy>): void {
    this.enemies.update((list) => list.map((e, i) => (i === at ? { ...e, ...change } : e)));
    this.changed.set(true);
  }

  add(): void {
    const first = this.lab()?.enemies[0]?.id;
    if (!first || this.total() >= this.lab()!.most) return;
    this.enemies.update((list) => [...list, { enemy: first, count: 1 }]);
    this.changed.set(true);
  }

  drop(at: number): void {
    this.enemies.update((list) => list.filter((_, i) => i !== at));
    this.changed.set(true);
  }

  count(at: number, event: Event): void {
    const others = this.total() - this.enemies()[at].count;
    const asked = Math.floor(Number((event.target as HTMLInputElement).value)) || 1;
    const count = Math.max(1, Math.min(asked, this.lab()!.most - others));
    (event.target as HTMLInputElement).value = String(count);
    this.setEnemy(at, { count });
  }

  kind(at: number, event: Event): void {
    this.setEnemy(at, { enemy: (event.target as HTMLSelectElement).value });
  }

  pet(event: Event): void {
    const type = (event.target as HTMLSelectElement).value;
    this.companion.set(type);
    this.petSkills.set((this.lab()?.companions.find((c) => c.id === type)?.skills ?? [])
      .slice(0, this.lab()!.companionSkills).map((s) => s.id));
  }

  petSkill(id: string, event: Event): void {
    const on = (event.target as HTMLInputElement).checked;
    this.petSkills.update((list) => (on ? [...list, id] : list.filter((s) => s !== id)));
  }

  number(event: Event, set: (n: number) => void): void {
    set(Math.max(0, Math.floor(Number((event.target as HTMLInputElement).value)) || 0));
  }

  readonly setStage = (n: number) => this.stage.set(Math.max(1, Math.min(n, this.lab()?.maxStage ?? 100)));
  readonly setSeed = (n: number) => this.seed.set(n);

  /** The build with the companion chosen here. */
  private chosen(): Build {
    const build = { ...this.build()! };
    const type = this.companion();
    if (!type) delete build.companion;
    else build.companion = { ...(build.companion?.type === type ? build.companion : {}), type, skills: this.petSkills() };
    return build;
  }

  async watch(): Promise<void> {
    const build = this.chosen();
    const stage = this.stage();
    const seed = this.seed();
    let what;
    if (this.custom()) {
      const encounter = {
        formatVersion: 1, id: 'custom', name: 'custom', note: '',
        waves: [{
          enterWhenLeft: 0,
          enemies: this.enemies().map((e) => ({ ...e, levelOffset: 0, hpScaleBp: 10000, atkScaleBp: 10000, variant: 'normal' })),
        }],
      };
      const cell = build.startCell ?? { col: 3, row: 1 };
      what = {
        kind: 'fight', path: '/api/gm/play', time: 0,
        body: {
          draft: { encounters: [encounter], route: null, campaigns: [] },
          party: [{ custom: build, col: cell.col, row: cell.row }],
          mode: 'encounter', id: 'custom', level: stage, seed, replay: 0,
        },
      };
    } else {
      what = { kind: 'fight', path: '/api/battle', time: 0, body: { custom: build, stage, preset: this.group(), seed } };
    }
    try {
      const { id } = await ask<{ id: string }>('/api/share', JSON.stringify({ what: { ...what, page: 'index.html' } }));
      location.assign(`/index.html?share=${id}`);
    } catch (error) {
      this.said.set((error as Error).message);
    }
  }

  /** all: every preset of the game; otherwise the group as it stands here. */
  async measure(all: boolean): Promise<void> {
    const group = this.custom() ? { enemies: this.enemies() } : { preset: this.group() };
    this.ownGroup.set(!all && this.custom());
    this.said.set('');
    try {
      this.job.set(await ask<Job>('/api/lab/jobs', JSON.stringify({
        build: this.chosen(), groups: all ? null : [group], seed: this.seed(),
      })));
      clearInterval(this.timer);
      this.timer = setInterval(() => void this.poll(), POLL_MS);
    } catch (error) {
      this.said.set((error as Error).message);
    }
  }

  cancel(): void {
    const job = this.job();
    if (job?.status !== 'running') return;
    void ask(`/api/lab/jobs/${job.id}/cancel`, '{}').then(() => this.poll()).catch(() => undefined);
  }

  shut(): void {
    this.dialog().nativeElement.close();
  }

  private async poll(): Promise<void> {
    const job = this.job();
    if (!job) return;
    try {
      const now = await ask<Job>(`/api/lab/jobs/${job.id}`);
      this.job.set(now);
      if (now.status !== 'running') clearInterval(this.timer);
    } catch (error) {
      clearInterval(this.timer);
      this.said.set((error as Error).message);
    }
  }

  private async open(): Promise<void> {
    const detail = this.detail();
    clearInterval(this.timer);
    this.cancel();
    this.build.set(null);
    this.report.set(null);
    this.job.set(null);
    this.code.set('');
    this.said.set('');
    this.seed.set(this.results().finalFightSeed);
    this.stage.set(Math.max(1, detail.row?.stage ?? 1));
    try {
      const path = `/api/balance/runs/${encodeURIComponent(this.run())}/builds/${encodeURIComponent(detail.card.name)}`
        + `?companion=${encodeURIComponent(detail.companion)}`;
      const response = await fetch(path);
      const text = await response.text();
      if (!response.ok) throw new Error(JSON.parse(text).error ?? 'เปิด build ของรอบนี้ไม่ได้');
      this.text = text;
      const build = JSON.parse(text) as Build;
      this.build.set(build);
      const [report, editor, lab] = await Promise.all([
        ask<Report>('/api/editor/check', text), ask<EditorData>('/api/editor/data'), ask<LabData>('/api/lab/data'),
      ]);
      this.report.set(report);
      this.editor.set(editor);
      this.lab.set(lab);
      this.companion.set(build.companion?.type ?? '');
      this.petSkills.set(build.companion?.skills ?? []);
      const preset = lab.presets.find((p) => p.id === this.preset()) ?? lab.presets[0];
      this.group.set(preset?.id ?? '');
      this.enemies.set(preset ? counted(preset) : []);
      this.changed.set(false);
    } catch (error) {
      this.said.set((error as Error).message);
    }
  }
}
