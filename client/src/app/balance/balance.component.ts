// The balance dashboard (task 45), at /play/?view=balance. It shows what the simulator wrote and asks the web
// to run it; it works nothing out itself.

import { HelpGuideComponent } from './help-guide.component';
import { HelpTipComponent } from './help-tip.component';
import { ChangeDetectionStrategy, Component, computed, OnDestroy, signal } from '@angular/core';
import { BuildModalComponent } from './build-modal.component';
import { BuilderComponent } from './builder.component';
import { bars, ChartDirective, heat, paint, spreads } from './charts';
import { ColourBook, seriesColour, SLOTS } from './colours';
import { RunHelperComponent } from './helper.component';
import { ImpactComponent } from './impact.component';
import { summary, type Plan, type PlanOptions } from './plan';
import { RunProgressComponent } from './progress.component';
import { RunFormComponent } from './run-form.component';
import { multiLine } from './series';
import { lineName,
  clear, detail, fromAddress, gains, grid, lineBests, picked, ranking, say, watched, toAddress, trend, unreadable, uses, watches, atLevel, classLevels,
  growth, grown, levelShown, runNotes, samePlan,
  type Filter, type Sort, type Tab,
} from './model';
import { WhatIfComponent } from './whatif.component';
import { ANY, type Comparison, type Results, type Run, type RunList } from './types';

const POLL_MS = 3000;
/** The trend looks no further back than this many runs. */
const TREND_RUNS = 10;

const STATUS: Record<Run['status'], string> = {
  queued: 'รอคิว', running: 'กำลังรัน', done: 'เสร็จ', failed: 'ไม่สำเร็จ', cancelled: 'ยกเลิกแล้ว',
  interrupted: 'ถูกขัดจังหวะ',
};
const STEPS: Record<string, string> = {
  search: 'ค้นหา build', boards: 'วัดกระดานอันดับ', 'item values': 'วัดค่าสุ่มไอเทม', 'item swing': 'หาไอเทมที่ทำให้แกว่ง', removals: 'ถอดทีละอย่าง',
  'other groups': 'วัดกับศัตรูกลุ่มอื่น', done: 'เสร็จ',
};

async function ask<T>(path: string, method = 'GET', body?: unknown): Promise<T> {
  const response = await fetch(path, {
    method,
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const answer = await response.json().catch(() => null);
  if (!response.ok) throw new Error(answer?.error ?? `${response.status} ${response.statusText}`);
  if (answer === null) throw new Error('ไฟล์ผลเสีย');
  return answer as T;
}

@Component({
  selector: 'app-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [HelpTipComponent, HelpGuideComponent, BuildModalComponent, BuilderComponent, ChartDirective, RunHelperComponent, RunProgressComponent, RunFormComponent, ImpactComponent, WhatIfComponent],
  templateUrl: './balance.component.html',
  styleUrl: './balance.component.css',
  host: { '(window:popstate)': 'back()' },
})
export class BalanceComponent implements OnDestroy {
  readonly filter = signal<Filter>(fromAddress(location.search));
  readonly list = signal<RunList | null>(null);
  /** The run shown with every level, and the level of it on the page. */
  private readonly full = signal<Results | null>(null);
  readonly results = computed(() => (this.full() ? atLevel(this.full()!, this.filter().level) : null));
  readonly options = signal<PlanOptions | null>(null);
  readonly reuse = signal<Plan | null>(null);
  readonly loading = signal(true);
  readonly problem = signal('');
  readonly said = signal('');
  readonly comparison = signal<Comparison | null>(null);
  readonly compareWith = signal('');
  readonly history = signal<{ run: Run; results: Results }[]>([]);
  readonly deleting = signal('');
  private readonly gameNames = signal<Record<string, string>>({});
  /** As the run shown called them, and for what it does not say, as the game calls them now. */
  readonly names = computed<Record<string, string>>(() =>
    ({ ...this.gameNames(), ...this.results()?.names?.things }));
  /** The colour each class has, from data/definitions/looks. */
  private readonly lookColours = signal<ReadonlyMap<string, number>>(new Map());
  private readonly classColours = computed<ReadonlyMap<string, number>>(() => new Map([
    ...this.lookColours(),
    ...(this.results()?.names?.classes ?? []).map((c) => [c.id, c.chart] as const),
  ]));
  private readonly colours = new ColourBook();

  private shown = '';
  private readonly files = new Map<string, Results>();
  private readonly timer = setInterval(() => void this.poll(), POLL_MS);

  readonly ANY = ANY;
  readonly clear = clear;
  readonly STATUS = STATUS;
  readonly tabs: { id: Tab; name: string }[] = [
    { id: 'board', name: 'อันดับ' }, { id: 'compare', name: 'เทียบสองรอบ' }, { id: 'trend', name: 'แนวโน้ม' },
    { id: 'whatif', name: 'ลองปรับไอเทม' }, { id: 'build', name: 'สร้างกราฟ' }, { id: 'runs', name: 'สั่งรัน' },
  ];

  readonly done = computed(() => this.list()?.runs.filter((r) => r.status === 'done') ?? []);
  readonly run = computed(() => this.done().find((r) => r.id === this.filter().run) ?? this.done()[0]);
  readonly busy = computed(() => this.list()?.runs.filter((r) => r.status === 'running' || r.status === 'queued') ?? []);
  /** The filter with what it leaves open filled in from the file. */
  readonly now = computed<Filter>(() => {
    const f = this.filter();
    const r = this.results();
    return { ...f, preset: r && !r.presets.includes(f.preset) ? r.presets[0] : f.preset };
  });

  readonly weapons = computed(() => [...new Set(this.results()?.builds.map((b) => b.weapon) ?? [])].sort());
  readonly runNotes = computed(() => (this.full() ? runNotes(this.full()!, this.filter().level) : []));
  readonly levels = computed(() => this.full()?.levels ?? []);
  readonly level = computed(() => (this.full() ? levelShown(this.full()!, this.filter().level) : 100));
  readonly counts = computed(() => [...new Set(this.results()?.builds.map((b) => classLevels(b).length) ?? [])].sort());
  readonly classesSeen = computed(() =>
    [...new Set(this.results()?.builds.flatMap((b) => classLevels(b).map((c) => c.id)) ?? [])].sort());
  readonly sortable = computed(() => this.results()?.overall.some((b) => b.entries.some((e) => e.rankMin !== undefined)));
  private readonly growthRows = computed(() =>
    (this.full() && this.levels().length > 1 ? growth(this.full()!, this.now().preset, this.now().companion) : []));
  readonly growPicks = computed(() => grown(this.now(),
    ranking(this.results()!, { ...this.now(), line: '', weapon: '', count: '', cls: '' }).map((r) => r.line),
    this.growthRows().map((g) => g.line)));
  readonly growChoices = computed(() => this.growthRows().map((g) => g.line));
  private readonly growColours = new ColourBook();
  private readonly growSlots = computed(() => this.growColours.slots(this.growPicks(), this.classColours()));
  readonly growOption = computed(() => multiLine(
    paint, this.levels().map((l) => `เลเวล ${l}`),
    this.growthRows().filter((g) => this.growPicks().includes(g.line))
      .map((g) => ({ name: this.line(g.line), values: g.stages, slot: this.growSlots().get(g.line) ?? null })),
    'ด่าน (ไม่เริ่มจาก 0)'));
  readonly growTable = computed(() => this.growthRows().filter((g) => this.growPicks().includes(g.line)));
  readonly rows = computed(() => (this.results() ? ranking(this.results()!, this.now()) : []));
  readonly spreadRows = computed(() => this.rows().filter((r) => r.rolls));
  readonly spreadOption = computed(() => spreads(this.spreadRows(), this.spreadRows().map((r) => `${r.place}. ${this.line(r.line)}`)));
  readonly bests = computed(() =>
    this.results() ? lineBests(this.results()!, this.now().preset, this.now().companion) : []);
  readonly bestsOption = computed(() =>
    bars(this.bests().map((b) => this.line(b.line)), this.bests().map((b) => b.stage), this.line(this.now().line)));
  readonly grid = computed(() => (this.results() ? grid(this.results()!, this.now().companion) : []));
  readonly gridOption = computed(() => heat(
    this.grid().map((g) => this.line(g.line)), this.results()?.presets ?? [], this.grid().map((g) => g.stages),
    this.line(this.now().line)));
  readonly gains = computed(() => (this.results() ? gains(this.results()!, this.now().preset) : []));
  readonly gainsOption = computed(() =>
    bars(this.gains().map((g) => this.line(g.line)), this.gains().map((g) => g.stages), this.line(this.now().line)));
  readonly used = computed(() => {
    const r = this.results();
    if (!r) return [];
    return [['stat', 'stat'], ['skill', 'สกิล'], ['item', 'ไอเทม']].map(([kind, title]) => {
      const rows = uses(r, kind, this.now().line);
      const labels = rows.map((u) => this.name(kind, u.id) + (u.fewChoices ? ' *' : ''));
      return { kind, title, rows, option: bars(labels, rows.map((u) => u.share), '') };
    });
  });
  readonly watches = computed(() => (this.results() ? watches(this.results()!) : []));
  readonly detail = computed(() => (this.results() && this.now().build ? detail(this.results()!, this.now()) : null));
  readonly trendRows = computed(() => trend(this.history(), this.now().preset));
  readonly trendPicks = computed(() => picked(
    this.now(), this.trendRows().map((t) => t.line), [...this.classColours().keys()]));
  readonly trendSlots = computed(() => this.colours.slots(this.trendPicks(), this.classColours()));
  readonly trendOption = computed(() => multiLine(
    paint,
    this.history().map((h) => h.run.at.slice(5, 16)),
    this.trendRows().map((t) => ({ name: this.line(t.line), values: t.stages, slot: this.trendSlots().get(t.line) ?? null })),
    'ด่าน (ไม่เริ่มจาก 0)'));
  readonly drop = computed(() => {
    const drops = this.results()?.drops ?? [];
    return drops.length ? Math.max(...drops.map((d) => d.searchStage - d.finalStage)) : 0;
  });

  constructor() {
    // The same ground, words and buttons as every other page.
    const link = document.createElement('link');
    link.rel = 'stylesheet';
    link.href = '/style.css';
    link.onload = () => this.filter.update((f) => ({ ...f }));
    document.head.append(link);
    document.title = 'Hexbound – แดชบอร์ด balance';
    void this.loadClassColours();
    void this.start();
  }

  ngOnDestroy(): void {
    clearInterval(this.timer);
  }

  back(): void {
    this.filter.set(fromAddress(location.search));
    void this.open();
  }

  go(change: Partial<Filter>): void {
    this.filter.update((f) => ({ ...f, ...change }));
    history.replaceState(null, '', toAddress(this.filter()));
    void this.open();
  }

  set(key: keyof Filter, event: Event): void {
    this.go({ [key]: (event.target as HTMLSelectElement).value });
  }

  sort(event: Event): void {
    this.go({ sort: (event.target as HTMLSelectElement).value as Sort });
  }

  /** The name of a thing as the game has it. */
  readonly SLOTS = SLOTS;
  readonly say = say;

  watchedName(w: Parameters<typeof watched>[0]): string {
    return watched(w, (kind, id) => this.name(kind, id));
  }

  swatch(line: string): string {
    return `var(--${seriesColour(this.trendSlots().get(line))})`;
  }

  togglePick(line: string): void {
    const picks = this.trendPicks();
    const next = picks.includes(line) ? picks.filter((l) => l !== line) : [...picks, line];
    this.go({ picks: next.join(',') || '-' });
  }

  private async loadClassColours(): Promise<void> {
    const looks = await ask<{ classes?: Record<string, { chart?: number }> }>('/api/looks').catch(() => null);
    this.lookColours.set(new Map(Object.entries(looks?.classes ?? {})
      .flatMap(([id, c]) => (c.chart ? [[id, c.chart] as [string, number]] : []))));
  }

  readonly classColourMap = this.classColours;
  readonly namer = (kind: string, id: string) => this.name(kind, id);

  chart(change: { chart: string; run?: string }): void {
    this.go({ chart: change.chart, ...(change.run === undefined ? {} : { run: change.run }) });
  }

  name(kind: string, id: string): string {
    if (kind === 'stat') return id.toUpperCase();
    if (kind === 'line' || kind === 'class') return this.line(id);
    if (kind === 'companion') return this.companion(id);
    return this.names()[kind === 'item' ? `item:${id}` : id] ?? id;
  }

  line(id: string): string {
    return lineName(this.results()?.names, id);
  }

  companion(label: string): string {
    if (label === 'none') return 'ไม่พาคู่หู';
    const [type, skills] = label.split(':');
    return `${type}: ${(skills ?? '').split('+').map((s) => this.names()[s] ?? s).join(' + ')}`;
  }

  stats(stats: Record<string, number>): string {
    return Object.entries(stats).filter(([, v]) => v > 0).map(([k, v]) => `${k.toUpperCase()} ${v}`).join(' · ');
  }

  skills(ids: string[]): string {
    return ids.map((id) => this.names()[id] ?? id).join(', ');
  }

  /** A link into another page for one build of this run. */
  link(page: 'index.html' | 'editor.html', build: string, companion: string, stage?: number): string {
    const r = this.results()!;
    const asked = new URLSearchParams({ run: this.run()!.id, build, companion });
    if (stage !== undefined) {
      asked.set('stage', String(stage));
      asked.set('preset', this.now().preset);
      // The first fight of the ones the stage was measured with.
      asked.set('seed', String(r.finalFightSeed));
    }
    return `/${page}?${asked}`;
  }

  progress(run: Run): string {
    const p = run.progress;
    if (!p) return 'กำลังเริ่ม';
    const left = p.secondsLeft === undefined || p.secondsLeft === null ? '' : ` เหลือราว ${Math.ceil(p.secondsLeft / 60)} นาที`;
    return `${STEPS[p.step] ?? p.step} ${Math.floor((100 * p.done) / Math.max(1, p.total))}%${left}`;
  }

  async importRun(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    this.said.set('กำลังนำเข้า…');
    try {
      const response = await fetch('/api/balance/import', {
        method: 'POST', headers: { 'Content-Type': 'application/zip' }, body: file,
      });
      const answer = await response.json().catch(() => null) as { id?: string; already?: boolean; error?: string } | null;
      if (!response.ok || !answer?.id) throw new Error(answer?.error ?? `${response.status} ${response.statusText}`);
      await this.refresh();
      this.said.set(answer.already ? 'มีผลนี้อยู่แล้ว กำลังเปิดรอบนั้น' : 'นำเข้าแล้ว');
      this.go({ tab: 'board', run: answer.id });
    } catch (error) {
      this.said.set((error as Error).message);
    } finally {
      // The same file chosen again is asked about again.
      input.value = '';
    }
  }

  async ran(): Promise<void> {
    this.said.set('');
    await this.refresh();
  }

  addGrow(event: Event): void {
    const line = (event.target as HTMLSelectElement).value;
    if (line) this.go({ grow: [...this.growPicks(), line].join(',') });
    (event.target as HTMLSelectElement).value = '';
  }

  dropGrow(line: string): void {
    this.go({ grow: this.growPicks().filter((l) => l !== line).join(',') || '-' });
  }

  growSwatch(line: string): string {
    return `var(--${seriesColour(this.growSlots().get(line))})`;
  }

  /** The classes of a row of the ranking, each with its colour and its share of the levels. */
  classBar(card: Parameters<typeof classLevels>[0] | undefined) {
    if (!card) return [];
    return classLevels(card).map((c) => ({
      ...c, name: this.line(c.id), colour: `var(--${seriesColour(this.classColours().get(c.id))})`,
    }));
  }

  /** What was asked of a run, short; a run asked by size has only the size. */
  asked(run: Run): string {
    return run.plan ? summary(run.plan, this.options()) : run.size;
  }

  useAgain(run: Run): void {
    this.reuse.set({ ...run.plan! });
    document.querySelector('app-run-form')?.scrollIntoView();
  }

  async cancel(run: Run): Promise<void> {
    await this.act('POST', `/api/balance/runs/${run.id}/cancel`, {}, 'ยกเลิกแล้ว');
  }

  async resume(run: Run): Promise<void> {
    await this.act('POST', `/api/balance/runs/${run.id}/resume`, {}, 'เข้าคิวใหม่แล้ว');
  }

  async pin(run: Run): Promise<void> {
    await this.act('POST', `/api/balance/runs/${run.id}/pin`, { pinned: !run.pinned }, run.pinned ? 'เลิกปักหมุด' : 'ปักหมุดแล้ว');
  }

  async remove(run: Run): Promise<void> {
    // Asked a second time on the button itself.
    if (this.deleting() !== run.id) {
      this.deleting.set(run.id);
      return;
    }
    this.deleting.set('');
    await this.act('DELETE', `/api/balance/runs/${run.id}`, undefined, 'ลบแล้ว');
  }

  async compare(event: Event): Promise<void> {
    this.compareWith.set((event.target as HTMLSelectElement).value);
    await this.loadComparison();
  }

  private async act(method: string, path: string, body: unknown, done: string): Promise<void> {
    try {
      await ask(path, method, body);
      this.said.set(done);
    } catch (error) {
      this.said.set((error as Error).message);
    }
    await this.refresh();
  }

  private async start(): Promise<void> {
    try {
      const [presets] = await Promise.all([ask<{ skillNames: Record<string, string> }>('/api/presets'), this.refresh()]);
      this.gameNames.set(presets.skillNames);
    } catch (error) {
      this.problem.set((error as Error).message);
    }
    await this.open();
    this.loading.set(false);
  }

  private async refresh(): Promise<void> {
    this.list.set(await ask<RunList>('/api/balance/runs'));
  }

  private async poll(): Promise<void> {
    if (!this.busy().length && this.filter().tab !== 'runs') return;
    try {
      await this.refresh();
      await this.open();
    } catch {
      // The web may be restarting; the next turn asks again.
    }
  }

  private async file(run: Run): Promise<Results> {
    const kept = this.files.get(run.id);
    if (kept) return kept;
    const read = await ask<Results>(`/api/balance/runs/${run.id}/results`);
    const bad = unreadable(read);
    if (bad) throw new Error(bad);
    const results = read;
    this.files.set(run.id, results);
    return results;
  }

  // Reads what the tab in view needs.
  private async open(): Promise<void> {
    const run = this.run();
    if (!this.options() && this.filter().tab === 'runs') {
      this.options.set(await ask<PlanOptions>('/api/balance/plan-options'));
    }
    if (!run) {
      this.full.set(null);
      this.shown = '';
      return;
    }
    if (run.id !== this.shown) {
      this.shown = run.id;
      this.problem.set('');
      try {
        this.full.set(await this.file(run));
      } catch (error) {
        this.full.set(null);
        this.problem.set((error as Error).message);
      }
    }
    if (this.filter().tab === 'trend') await this.loadHistory(run);
    if (this.filter().tab === 'compare') await this.loadComparison();
  }

  private async loadHistory(run: Run): Promise<void> {
    const same = this.done().filter((r) => r.size === run.size).slice(0, TREND_RUNS).reverse();
    const read = await Promise.all(same.map(async (r) => {
      try {
        return { run: r, results: await this.file(r) };
      } catch {
        // A broken or older file has no place in the trend.
        return null;
      }
    }));
    const mine = await this.file(run);
    this.history.set(read.filter((r) => r !== null).filter((r) => samePlan(r.results, mine))
      .map((r) => ({ run: r.run, results: atLevel(r.results, this.filter().level) })));
  }

  private async loadComparison(): Promise<void> {
    const after = this.run();
    const before = this.compareWith() || this.done().find((r) => r.id !== after?.id)?.id;
    if (!after || !before || before === after.id) {
      this.comparison.set(null);
      return;
    }
    this.compareWith.set(before);
    try {
      this.comparison.set(await ask<Comparison>(`/api/balance/compare?before=${before}&after=${after.id}`));
      this.said.set('');
    } catch (error) {
      this.comparison.set(null);
      this.said.set((error as Error).message);
    }
  }
}
