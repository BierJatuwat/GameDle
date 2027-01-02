// The bar of one running search, above the queue (task 51). It asks once a second and moves the light between
// what it is told.

import {
  ChangeDetectionStrategy, Component, computed, ElementRef, inject, input, OnDestroy, OnInit, signal, viewChild,
} from '@angular/core';
import { HelperService } from './helper';
import { advance, heard, type Light, LOST_AFTER_MS, parts, percent, place } from './progress';
import type { Run } from './types';

const ASK_MS = 1000;

@Component({
  selector: 'app-run-progress',
  styleUrl: './progress.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="run-bar" [class.lost]="lost()">
      <p class="run-head"><span>{{ run().size }} · seed {{ run().seed }}</span> <strong>{{ percent(bar().filled) }}</strong></p>
      <div class="track" role="progressbar" aria-valuemin="0" aria-valuemax="100"
        [attr.aria-label]="'ความคืบหน้า ' + run().size + ' seed ' + run().seed"
        [attr.aria-valuenow]="bar().filled * 100" [attr.aria-valuetext]="percent(bar().filled)">
        <span class="part server" [style.width.%]="bar().server * 100"></span>
        <span class="part mine" [style.width.%]="bar().mine * 100"></span>
        <span class="part team" [style.width.%]="bar().team * 100"></span>
        <span #light class="light"></span>
      </div>
      <p class="run-foot">
        <span><span class="dot" aria-hidden="true"></span>Server {{ server().toLocaleString('en-US') }} build</span>
        <span>{{ left() }}</span>
      </p>
      <p class="run-state" role="status">{{ lost() ? 'Server ขาดการติดต่อ' : '' }}</p>
    </div>
  `,
})
export class RunProgressComponent implements OnInit, OnDestroy {
  readonly run = input.required<Run>();
  private readonly progress = signal<Run['progress']>(undefined);
  readonly lost = signal(false);
  private readonly lightElement = viewChild<ElementRef<HTMLElement>>('light');

  private light: Light | null = null;
  private lastHeard = performance.now();
  private most = 0;
  private timer = 0;
  private frame = 0;
  private drawn = 0;

  readonly percent = percent;
  private readonly helper = inject(HelperService);
  private readonly now = computed(() => this.progress() ?? this.run().progress);
  readonly builds = computed(() => this.now()?.builds ?? 0);
  readonly bar = computed(() => {
    const p = this.now();
    // What helpers measured is part of the count: this machine's own, the others', and the server has the rest.
    const helping = this.helper.helping();
    const of = helping.run === this.run().id ? helping : null;
    const mine = of?.mine ?? 0;
    const team = Math.max(0, (of?.helped ?? 0) - mine);
    return parts(p?.done ?? 0, p?.total ?? 0, Math.max(0, this.builds() - mine - team), mine, team);
  });
  readonly server = computed(() => {
    const helping = this.helper.helping();
    return Math.max(0, this.builds() - (helping.run === this.run().id ? helping.helped : 0));
  });
  readonly left = computed(() => {
    const seconds = this.now()?.secondsLeft;
    return seconds === undefined || seconds === null ? 'กำลังประมาณเวลา' : `เหลือราว ${Math.ceil(seconds / 60)} นาที`;
  });

  ngOnInit(): void {
    this.take(this.run().progress);
    this.timer = window.setInterval(() => void this.ask(), ASK_MS);
    this.drawn = performance.now();
    this.frame = requestAnimationFrame(this.draw);
  }

  ngOnDestroy(): void {
    clearInterval(this.timer);
    cancelAnimationFrame(this.frame);
  }

  private async ask(): Promise<void> {
    try {
      const response = await fetch(`/api/balance/runs/${this.run().id}/progress`, { signal: AbortSignal.timeout(5000) });
      if (!response.ok) throw new Error(response.statusText);
      const answer = await response.json() as { progress?: Run['progress'] };
      this.lastHeard = performance.now();
      this.lost.set(false);
      this.take(answer.progress);
    } catch {
      this.lost.set(performance.now() - this.lastHeard > LOST_AFTER_MS);
    }
  }

  private take(progress: Run['progress']): void {
    if (!progress) return;
    // The bar does not go back.
    const total = Math.max(1, progress.total);
    this.most = Math.max(this.most, progress.done / total);
    this.progress.set({ ...progress, done: this.most * total });
    this.light = heard(this.light, progress.builds ?? 0);
  }

  private readonly draw = (at: number): void => {
    const ms = Math.min(250, at - this.drawn);
    this.drawn = at;
    const element = this.lightElement()?.nativeElement;
    // Out of reach it stays where it was.
    if (this.light && element && !this.lost()) {
      this.light = advance(this.light, ms);
      const p = place(this.light.shown);
      element.style.left = `${p * 100}%`;
      element.style.transform = `translateX(${-p * 100}%)`;
    }
    this.frame = requestAnimationFrame(this.draw);
  };
}
