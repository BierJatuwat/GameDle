// Impact check (task 53): the champions of a finished run measured again with the numbers as they are now. The
// server measures; this page only asks and shows.

import { HelpTipComponent } from './help-tip.component';
import { ChangeDetectionStrategy, Component, computed, input, OnDestroy, OnInit, signal } from '@angular/core';
import { about, moved, type ImpactList, type ImpactResults } from './impact';
import { duration } from './plan';

const POLL_MS = 3000;

const STATUS: Record<string, string> = {
  queued: 'รอคิว', running: 'กำลังวัด', done: 'เสร็จ', failed: 'ไม่สำเร็จ', cancelled: 'ยกเลิกแล้ว',
  interrupted: 'ถูกขัดจังหวะ',
};

@Component({
  selector: 'app-impact',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [HelpTipComponent],
  templateUrl: './impact.component.html',
  styleUrls: ['./balance.component.css', './run-form.component.css'],
})
export class ImpactComponent implements OnInit, OnDestroy {
  /** The names of lines. */
  readonly names = input<(kind: string, id: string) => string>((_, id) => id);

  readonly list = signal<ImpactList | null>(null);
  readonly base = signal('');
  readonly shown = signal<{ id: string; result: ImpactResults } | null>(null);
  readonly said = signal('');
  readonly duration = duration;
  readonly STATUS = STATUS;
  private timer: ReturnType<typeof setInterval> | undefined;

  readonly chosen = computed(() => {
    const list = this.list();
    return list?.bases.find((b) => b.id === (this.base() || list.suggested)) ?? list?.bases[0];
  });
  readonly why = computed(() => {
    if (!this.list()?.bases.length) return 'ต้องมีรอบที่รันเสร็จแล้วก่อน';
    return this.list()!.mayStart ? '' : 'ต้องมีสิทธิ์ gm ขึ้นไป';
  });
  readonly notes = computed(() => (this.shown() ? about(this.shown()!.result) : []));
  readonly groups = computed(() => (this.shown() ? moved(this.shown()!.result) : []));

  ngOnInit(): void {
    void this.refresh();
    this.timer = setInterval(() => {
      if (this.list()?.checks.some((c) => c.view.status === 'queued' || c.view.status === 'running')) void this.refresh();
    }, POLL_MS);
  }

  ngOnDestroy(): void {
    clearInterval(this.timer);
  }

  choose(event: Event): void {
    this.base.set((event.target as HTMLSelectElement).value);
  }

  async start(): Promise<void> {
    await this.send('/api/balance/impact', { base: this.chosen()!.id }, 'เข้าคิวแล้ว');
  }

  async cancel(id: string): Promise<void> {
    await this.send(`/api/balance/runs/${id}/cancel`, {}, 'ยกเลิกแล้ว');
  }

  async open(id: string): Promise<void> {
    const response = await fetch(`/api/balance/impact/${id}`);
    if (response.ok) this.shown.set({ id, result: await response.json() });
    else this.said.set('อ่านผลไม่ได้');
  }

  baseName(id: string): string {
    const found = this.list()?.bases.find((b) => b.id === id);
    return found ? `${found.at.slice(0, 16)} · ${found.size} · seed ${found.seed}` : id;
  }

  line(id: string): string {
    return this.names()('line', id);
  }

  private async send(path: string, body: unknown, done: string): Promise<void> {
    const response = await fetch(path, {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
    });
    const answer = await response.json().catch(() => null);
    this.said.set(response.ok ? done : answer?.error ?? `${response.status} ${response.statusText}`);
    await this.refresh();
  }

  private async refresh(): Promise<void> {
    const response = await fetch('/api/balance/impact').catch(() => null);
    // The web may be restarting; the next turn asks again.
    if (response?.ok) this.list.set(await response.json());
  }
}
