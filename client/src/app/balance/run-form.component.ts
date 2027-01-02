// Asking for a run (task 53): ready plans as cards, every choice a button, and a bar that always says how long the
// plan as it stands would take. The server works out the time and says who may ask; this page only shows it.

import { HelpTipComponent } from './help-tip.component';
import { ChangeDetectionStrategy, Component, computed, effect, input, OnDestroy, output, signal } from '@angular/core';
import {
  cautions, duration, latestOnly, shapeOf, toggled, type Estimate, type Plan, type PlanOptions, type Shape,
} from './plan';

/** How long the choices rest before the server is asked. */
const REST_MS = 250;

@Component({
  selector: 'app-run-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [HelpTipComponent],
  templateUrl: './run-form.component.html',
  styleUrls: ['./balance.component.css', './run-form.component.css'],
})
export class RunFormComponent implements OnDestroy {
  readonly options = input.required<PlanOptions>();
  readonly ready = input(true);
  /** The plan of an old run, to start from. */
  readonly reuse = input<Plan | null>(null);
  /** The names of classes. */
  readonly names = input<(kind: string, id: string) => string>((_, id) => id);
  readonly ran = output<void>();

  readonly duration = duration;
  readonly plan = signal<Plan | null>(null);
  readonly estimate = signal<Estimate | null>(null);
  readonly allowed = signal(false);
  readonly waiting = signal(true);
  readonly said = signal('');
  readonly sending = signal(false);
  private timer: ReturnType<typeof setTimeout> | undefined;

  readonly shape = computed(() => (this.plan() ? shapeOf(this.plan()!, this.options().shapes) : ''));
  readonly shapeName = computed(() => this.options().shapes.find((s) => s.id === this.shape())?.name ?? 'กำหนดเอง');
  readonly cautions = computed(() => (this.plan() ? cautions(this.plan()!, this.options()) : []));
  readonly levelIds = computed(() => this.options().levels.map((l) => l.characterLevel));
  /** Why the button cannot be pressed, said beside it; '' when it can. */
  readonly why = computed(() => {
    if (!this.ready()) return 'มีเว็บอีกตัวใช้โฟลเดอร์ผลอยู่';
    if (this.sending()) return 'กำลังส่ง';
    if (this.waiting()) return 'กำลังคำนวณเวลา';
    const e = this.estimate();
    if (!e) return this.said() || 'คำนวณเวลาไม่ได้';
    if (this.allowed()) return '';
    return e.needsOwner
      ? `เกิน ${duration(this.options().ownerAbove)} ต้องให้ owner สั่ง`
      : 'ต้องมีสิทธิ์ gm ขึ้นไป';
  });

  private readonly ask = latestOnly<Plan, { estimate: Estimate; allowed: boolean }>(
    async (plan) => {
      const response = await fetch(`/api/balance/estimate?plan=${encodeURIComponent(JSON.stringify(plan))}`);
      const answer = await response.json();
      if (!response.ok) throw new Error(answer?.error ?? response.statusText);
      return answer;
    },
    (answer) => {
      this.estimate.set(answer.estimate);
      this.allowed.set(answer.allowed);
      this.said.set('');
      this.waiting.set(false);
    },
    (error) => {
      this.estimate.set(null);
      this.said.set((error as Error).message);
      this.waiting.set(false);
    });

  constructor() {
    effect(() => {
      const reuse = this.reuse();
      const standard = this.options().shapes.find((s) => s.id === 'standard') ?? this.options().shapes[0];
      this.choose(reuse ?? standard.plan);
    });
  }

  ngOnDestroy(): void {
    clearTimeout(this.timer);
  }

  choose(plan: Plan): void {
    this.plan.set({ ...plan });
    this.waiting.set(true);
    clearTimeout(this.timer);
    this.timer = setTimeout(() => void this.ask(this.plan()!), REST_MS);
  }

  pick(shape: Shape): void {
    this.choose({ ...shape.plan, seed: this.plan()?.seed ?? 1 });
  }

  change(change: Partial<Plan>): void {
    this.choose({ ...this.plan()!, ...change });
  }

  flip<K extends 'classes' | 'levels' | 'presets' | 'companions'>(key: K, id: Plan[K][number], all: Plan[K]): void {
    this.change({ [key]: toggled<Plan[K][number]>(this.plan()![key], id, all) });
  }

  has(list: readonly unknown[], id: unknown): boolean {
    return list.includes(id);
  }

  seed(event: Event): void {
    const asked = Math.round(+(event.target as HTMLInputElement).value);
    this.change({ seed: Math.min(this.options().maxSeed, Math.max(1, asked || 1)) });
  }

  async send(): Promise<void> {
    if (this.why()) return;
    this.sending.set(true);
    try {
      const response = await fetch('/api/balance/runs', {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ plan: this.plan() }),
      });
      const answer = await response.json().catch(() => null);
      if (!response.ok) throw new Error(answer?.error ?? `${response.status} ${response.statusText}`);
      this.said.set('สั่งรันแล้ว');
      this.ran.emit();
    } catch (error) {
      this.said.set((error as Error).message);
    } finally {
      this.sending.set(false);
    }
  }
}
