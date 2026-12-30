// The "try an item" tab (task 46). Drafts are chosen and sent to the simulator; every number, verdict and
// sentence shown is its own. Nothing here publishes a draft.

import { ChangeDetectionStrategy, Component, computed, input, OnDestroy, signal } from '@angular/core';
import { ChartDirective, steps } from './charts';
import type { Check, CheckList, CheckResult, CheckLine } from './types';

const POLL_MS = 3000;

const STATUS: Record<string, string> = {
  queued: 'รอคิว', running: 'กำลังรัน', done: 'เสร็จ', failed: 'ไม่สำเร็จ', cancelled: 'ยกเลิกแล้ว',
  interrupted: 'ถูกขัดจังหวะ',
};
const VERDICTS: Record<string, string> = {
  up: '▲ แรงขึ้น', down: '▼ อ่อนลง', same: '= ไม่ต่าง', unsure: '? ยังไม่แน่ใจ', mixed: '▲▼ ขึ้นบางสายลงบางสาย',
};

async function ask<T>(path: string, body?: unknown): Promise<T> {
  const response = await fetch(path, body === undefined ? undefined : {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  });
  const answer = await response.json().catch(() => null);
  if (!response.ok) throw new Error(answer?.error ?? `${response.status} ${response.statusText}`);
  if (answer === null) throw new Error('ไฟล์ผลเสีย');
  return answer as T;
}

@Component({
  selector: 'app-whatif',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ChartDirective],
  templateUrl: './whatif.component.html',
  styleUrl: './balance.component.css',
})
export class WhatIfComponent implements OnDestroy {
  /** The names of skills and items as the game has them. */
  readonly names = input<Record<string, string>>({});

  readonly list = signal<CheckList | null>(null);
  readonly result = signal<CheckResult | null>(null);
  readonly chosen = signal<string[]>([]);
  readonly size = signal<'quick' | 'full'>('quick');
  readonly base = signal('');
  readonly shown = signal('');
  readonly preset = signal('');
  readonly said = signal('');

  private read = '';
  private readonly timer = setInterval(() => void this.poll(), POLL_MS);

  readonly STATUS = STATUS;
  readonly VERDICTS = VERDICTS;

  readonly check = computed(() => {
    const checks = this.list()?.checks ?? [];
    return checks.find((c) => c.id === this.shown()) ?? checks[0];
  });
  readonly presets = computed(() => this.result()?.byPreset.map((p) => p.preset) ?? []);
  /** The rows of the group chosen, or the simulator's averages over the groups. */
  readonly rows = computed(() => {
    const r = this.result();
    if (!r) return [];
    return this.preset() ? r.byLine.filter((l) => l.preset === this.preset()) : r.averages;
  });
  readonly chart = computed(() => steps(this.rows().map((r) => r.line), this.rows()));

  constructor() {
    void this.refresh();
  }

  ngOnDestroy(): void {
    clearInterval(this.timer);
  }

  toggle(id: string, event: Event): void {
    const on = (event.target as HTMLInputElement).checked;
    this.chosen.update((c) => (on ? [...c, id] : c.filter((x) => x !== id)));
  }

  value(event: Event): string {
    return (event.target as HTMLSelectElement).value;
  }

  setSize(event: Event): void {
    this.size.set(this.value(event) as 'quick' | 'full');
  }

  async start(): Promise<void> {
    try {
      const run = await ask<Check>('/api/balance/whatif', { size: this.size(), ids: this.chosen(), base: this.base() });
      this.shown.set(run.id);
      this.said.set('ส่งให้ตัวจำลองแล้ว');
    } catch (error) {
      this.said.set((error as Error).message);
    }
    await this.refresh();
  }

  async cancel(check: Check): Promise<void> {
    try {
      await ask(`/api/balance/whatif/${check.id}/cancel`, {});
    } catch (error) {
      this.said.set((error as Error).message);
    }
    await this.refresh();
  }

  async open(id: string): Promise<void> {
    this.shown.set(id);
    await this.load();
  }

  item(id: string): string {
    return this.names()[`item:${id}`] ?? this.result()?.items.find((i) => i.id === id)?.name ?? id;
  }

  words(difference: string): string {
    return difference.replace(/([a-z][a-z0-9-]*)/g, (id) => this.names()[id] ?? this.names()[`item:${id}`] ?? id);
  }

  signed(n: number): string {
    return n > 0 ? `+${n}` : String(n);
  }

  /** Opens the fight of a build with the drafted items, on the replay page. */
  async watch(line: Pick<CheckLine, 'file' | 'preset' | 'after'>): Promise<void> {
    const id = this.check()!.id;
    try {
      const custom = await ask<unknown>(`/api/balance/whatif/${id}/builds/${line.file}`);
      sessionStorage.setItem('fight', JSON.stringify({
        custom, stage: Math.max(1, Math.floor(line.after)), preset: line.preset, seed: 1,
        draft: { whatif: id, name: line.file },
      }));
      window.open('/index.html#custom', '_blank');
    } catch (error) {
      this.said.set((error as Error).message);
    }
  }

  fileOf(line: string, preset: string): CheckLine | undefined {
    return this.result()?.byLine.find((l) => l.line === line && l.preset === preset);
  }

  private async refresh(): Promise<void> {
    try {
      this.list.set(await ask<CheckList>('/api/balance/whatif'));
      await this.load();
    } catch (error) {
      this.said.set((error as Error).message);
    }
  }

  private async poll(): Promise<void> {
    if (this.list()?.checks.some((c) => c.status === 'queued' || c.status === 'running')) await this.refresh();
  }

  private async load(): Promise<void> {
    const check = this.check();
    const wanted = check?.status === 'done' ? check.id : '';
    if (wanted === this.read) return;
    this.read = wanted;
    this.preset.set('');
    this.result.set(null);
    if (!wanted) return;
    try {
      const result = await ask<CheckResult>(`/api/balance/whatif/${wanted}`);
      if (this.read === wanted) this.result.set(result);
    } catch (error) {
      this.said.set((error as Error).message);
    }
  }
}
