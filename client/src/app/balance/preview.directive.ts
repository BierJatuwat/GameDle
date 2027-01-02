// The ▶ of the other pages, on a card of this one.

import { Directive, effect, ElementRef, inject, input } from '@angular/core';
import { previewButton } from '../../../../src/IdleRpg.Web/wwwroot/preview.js';

@Directive({ selector: '[appPreview]' })
export class PreviewDirective {
  readonly kind = input.required<'skill' | 'item'>();
  readonly thing = input.required<string>();
  readonly name = input.required<string>();
  readonly weapon = input<string | null | undefined>(null);

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  constructor() {
    effect(() => {
      const button = previewButton(this.kind(), this.thing(), this.name(), () => this.weapon() ?? null);
      this.host.nativeElement.replaceChildren(button);
    });
  }
}
