// The frame every floating window shares: title bar, close, drag, click to the front.

import { CdkDrag, CdkDragHandle, type CdkDragEnd } from '@angular/cdk/drag-drop';
import { afterNextRender, Component, computed, ElementRef, inject, input, output } from '@angular/core';

@Component({
  selector: 'app-window',
  imports: [CdkDrag, CdkDragHandle],
  template: `
    <section
      class="window" role="dialog" tabindex="-1" [attr.aria-label]="heading()"
      cdkDrag cdkDragBoundary="body" [cdkDragFreeDragPosition]="position()"
      (cdkDragEnded)="dropped($event)" [style.z-index]="10 + z()"
      (pointerdown)="front.emit()" (focusin)="front.emit()">
      <header cdkDragHandle>
        <h2>{{ heading() }}</h2>
        <kbd>{{ hotkey() }}</kbd>
        <button type="button" aria-label="ปิดหน้าต่าง" (pointerdown)="$event.stopPropagation()" (click)="closed.emit()">✕</button>
      </header>
      <div class="body"><ng-content /></div>
    </section>
  `,
  styles: `
    .window { position: fixed; left: 0; top: 0; width: 320px; max-height: 55vh; display: flex; flex-direction: column;
      background: var(--ui-panel); color: var(--ui-text); border: 1px solid var(--ui-border); border-radius: 8px;
      box-shadow: 0 8px 24px var(--ui-shadow); }
    header { display: flex; align-items: center; gap: 8px; padding: 6px 8px 6px 12px; cursor: move;
      border-bottom: 1px solid var(--ui-border); touch-action: none; user-select: none; }
    h2 { flex: 1; margin: 0; font-size: 14px; }
    kbd { font-size: 11px; color: var(--ui-muted); border: 1px solid var(--ui-border); border-radius: 3px; padding: 0 5px; }
    button { background: none; border: 0; color: inherit; font: inherit; cursor: pointer; padding: 0 6px; }
    .body { overflow: auto; padding: 8px 12px; font-size: 13px; }
    @media (max-width: 699px) {
      .window { transform: none !important; width: 100vw; height: 100%; max-height: 100%; border-radius: 0; border: 0; }
      header { cursor: default; }
    }
  `,
})
export class FrameComponent {
  readonly heading = input.required<string>();
  readonly hotkey = input.required<string>();
  readonly x = input.required<number>();
  readonly y = input.required<number>();
  readonly z = input.required<number>();
  // A new object only when the place changes, or a drag under way would be put back by every redraw.
  readonly position = computed(() => ({ x: this.x(), y: this.y() }));
  readonly front = output<void>();
  readonly closed = output<void>();
  readonly moved = output<{ x: number; y: number; width: number; height: number }>();
  private readonly element: ElementRef<HTMLElement> = inject(ElementRef);

  constructor() {
    afterNextRender(() => (this.element.nativeElement.firstElementChild as HTMLElement).focus());
  }

  dropped(event: CdkDragEnd): void {
    const at = event.source.getFreeDragPosition();
    const box = event.source.element.nativeElement;
    this.moved.emit({ x: at.x, y: at.y, width: box.offsetWidth, height: box.offsetHeight });
  }
}
