// The part of a running search a teammate helps with (task 52): the button, this machine's own bar and the names
// of those helping. Names and counts only, as the server says them.

import { ChangeDetectionStrategy, Component, computed, inject, input, OnDestroy, OnInit, signal } from '@angular/core';
import { cores, HelperService } from './helper';
import type { Run } from './types';

@Component({
  selector: 'app-run-helper',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    :host { display: block; max-width: 720px; margin: 0 0 16px; }
    .row { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; margin: 8px 0; }
    .row .gap { margin-left: auto; }
    .track { flex: 1; min-width: 160px; height: 12px; overflow: hidden; background: var(--highest); border-radius: var(--round); }
    .fill { display: block; height: 100%; background: var(--run-mine); }
    .dot { display: inline-block; width: 8px; height: 8px; border-radius: 50%; margin-right: 8px; }
    .dot.mine { background: var(--run-mine); }
    .dot.team { background: var(--run-team); }
    ul { list-style: none; margin: 4px 0; padding-left: 16px; }
    li { display: flex; justify-content: space-between; gap: 12px; max-width: 360px; }
    @media (max-width: 700px) { :host { display: none; } }
  `,
  template: `
    @if (helper.available()) {
      @if (now().state === 'helping') {
        <div class="row">
          <span><span class="dot mine" aria-hidden="true"></span>เครื่องนี้ <strong>{{ now().mine.toLocaleString('en-US') }}</strong> build</span>
          <button type="button" class="gap" (click)="helper.stop()">หยุดช่วย</button>
        </div>
        <div class="row">
          <div class="track" role="progressbar" aria-label="หนึ่งร้อย build ของเครื่องนี้" aria-valuemin="0" aria-valuemax="100" [attr.aria-valuenow]="now().mine % 100">
            <span class="fill" [style.width.%]="now().mine % 100"></span>
          </div>
          <span>{{ now().mine % 100 }} จาก 100 build</span>
        </div>
      } @else {
        <div class="row">
          <button type="button" [disabled]="now().state === 'loading'" (click)="help()">{{ now().state === 'loading' ? 'กำลังเตรียม…' : 'ช่วยรัน' }}</button>
          <label>คอร์
            <select [disabled]="now().state === 'loading'" (change)="chosen.set(+$any($event.target).value)">
              @for (n of choices; track n) { <option [value]="n" [selected]="n === chosen()">{{ n }}</option> }
            </select>
          </label>
          @if (now().mine > 0) { <span>เครื่องนี้ช่วยรอบนี้แล้ว {{ now().mine.toLocaleString('en-US') }} build</span> }
        </div>
        <p class="note">เป็นตัวช่วยเสริม เบราว์เซอร์วัดช้ากว่า server หลายเท่า ต้องเปิดแท็บนี้ไว้และเครื่องต้องไม่ sleep</p>
      }
      <p role="status">{{ now().message }}</p>
      @if (now().team.length) {
        <p><span class="dot team" aria-hidden="true"></span>ทีมที่กำลังช่วย</p>
        <ul>
          @for (m of now().team; track m.name) { <li><span>{{ m.name }}</span><span>{{ m.builds.toLocaleString('en-US') }} build</span></li> }
        </ul>
      }
    }
    @if (helper.outdated()) { <p class="note">ตัวช่วยรันของ server นี้เก่ากว่าโปรแกรม ให้เจ้าของ server build ใหม่ (node browser/publish.mjs)</p> }
    @if (run().progress?.rejected; as wrong) { <p class="note">พบผลจากเครื่องช่วยไม่ตรง {{ wrong }} ครั้ง ผลนั้นถูกทิ้งและ server วัดเอง</p> }
  `,
})
export class RunHelperComponent implements OnInit, OnDestroy {
  readonly run = input.required<Run>();
  readonly helper = inject(HelperService);
  readonly now = computed(() => this.helper.helping());

  private readonly limit = cores(navigator.hardwareConcurrency, (navigator as Navigator & { deviceMemory?: number }).deviceMemory);
  readonly choices = Array.from({ length: this.limit.most }, (_, i) => i + 1);
  readonly chosen = signal(this.limit.start);
  private unwatch: () => void = () => undefined;

  ngOnInit(): void {
    this.unwatch = this.helper.watch(this.run().id, this.run().dataVersion);
  }

  // Helping goes on while the page is open, whichever part of the dashboard is looked at.
  ngOnDestroy(): void {
    this.unwatch();
  }

  help(): void {
    void this.helper.start(this.run().id, this.run().dataVersion, this.chosen());
  }
}
