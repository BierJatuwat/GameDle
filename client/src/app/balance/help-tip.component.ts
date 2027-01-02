// The mark beside a heading, a choice or a column (task 53): point at it, tap it or reach it with the keyboard to
// read what it is; Escape closes it. Any page of the app may use it with the id of a term.

import {
  type AfterViewInit, ChangeDetectionStrategy, Component, type ElementRef, input, signal, viewChild,
} from '@angular/core';
import { explainer, helpWords, type HelpTerm } from './help';

@Component({
  selector: 'app-help-tip',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<button #mark type="button" [attr.aria-label]="'คำอธิบาย' + (said() ? ': ' + said() : '')">ⓘ</button>`,
  styles: `
    :host { display: inline-block; vertical-align: middle; }
    button {
      border: 0; background: none; color: var(--ink-soft); padding: 0; min-height: 24px; min-width: 24px;
      font: 14px/1 var(--body); cursor: help; text-transform: none;
    }
    button:hover:not(:disabled) { background: none; color: var(--accent); }
  `,
})
export class HelpTipComponent implements AfterViewInit {
  readonly term = input.required<string>();
  readonly said = signal('');
  private readonly mark = viewChild.required<ElementRef<HTMLButtonElement>>('mark');
  private found: HelpTerm | undefined;

  ngAfterViewInit(): void {
    void this.attach();
  }

  private async attach(): Promise<void> {
    const [words, explain] = await Promise.all([helpWords(), explainer()]);
    this.found = words.get(this.term());
    this.said.set(this.found?.name ?? '');
    explain(this.mark().nativeElement, () => [this.found?.summary, this.found?.detail]
      .filter((text) => !!text)
      .map((text) => Object.assign(document.createElement('p'), { textContent: text })));
  }
}
