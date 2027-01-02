// "How to use" (task 53): the button at the top of the dashboard and its short panel. Its words are the terms of
// the glossary that cover "howto", in the order of the file.

import { ChangeDetectionStrategy, Component, type ElementRef, signal, viewChild } from '@angular/core';
import { helpWords, type HelpTerm } from './help';

@Component({
  selector: 'app-help-guide',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button type="button" (click)="open()">วิธีใช้</button>
    <dialog #panel aria-label="วิธีใช้">
      @for (t of parts(); track t.id) {
        <h3>{{ t.name }}</h3>
        <p>{{ t.summary }}</p>
        <p class="soft">{{ t.detail }}</p>
      }
      <form method="dialog"><button type="submit">ปิด</button></form>
    </dialog>
  `,
  styles: `
    :host { margin-left: auto; }
    dialog {
      max-width: min(560px, calc(100vw - 24px)); background: var(--low); color: var(--ink);
      border: 1px solid var(--line); border-radius: var(--round-card); padding: 16px;
    }
    dialog::backdrop { background: var(--backdrop); }
    h3 { font: 700 16px var(--display); margin: 12px 0 4px; }
    p { margin: 2px 0; }
    .soft { color: var(--ink-soft); font-size: 12px; }
  `,
})
export class HelpGuideComponent {
  readonly parts = signal<HelpTerm[]>([]);
  private readonly panel = viewChild.required<ElementRef<HTMLDialogElement>>('panel');

  async open(): Promise<void> {
    this.parts.set([...(await helpWords()).values()].filter((t) => t.covers?.includes('howto')));
    this.panel().nativeElement.showModal();
  }
}
