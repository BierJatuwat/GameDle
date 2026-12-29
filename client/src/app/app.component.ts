import { Component, ElementRef, OnDestroy, signal, viewChild, afterNextRender } from '@angular/core';
import type { Fight } from '../replay/types';
import type { EffectLooks } from '../scene/effects';
import type { Models } from '../scene/models';
import { FightStage, type Words } from '../scene/stage';
import { loadTheme, themeId } from '../ui/theme';

const json = async <T>(path: string, body?: unknown): Promise<T> => {
  const response = await fetch(path, body === undefined ? undefined : {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  });
  const answer = await response.json();
  if (!response.ok) throw new Error(answer.error ?? response.statusText);
  return answer as T;
};

@Component({
  selector: 'app-root',
  template: `
    <div class="board" #board><canvas #canvas></canvas></div>
    @if (problem()) { <p class="problem">{{ problem() }}</p> }
  `,
  styles: `
    :host { display: block; height: 100%; }
    .problem { position: fixed; top: 8px; left: 8px; margin: 0; padding: 8px 12px; background: var(--ui-panel);
      border: 1px solid var(--ui-border); }
  `,
})
export class AppComponent implements OnDestroy {
  private readonly board = viewChild.required<ElementRef<HTMLDivElement>>('board');
  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('canvas');
  readonly problem = signal<string | null>(null);
  private stage: FightStage | null = null;
  private frame = 0;

  constructor() {
    afterNextRender(() => void this.begin());
  }

  private async begin(): Promise<void> {
    try {
      const theme = await loadTheme(themeId(location.search, ngDevMode !== false));
      const [models, looks, words, presets] = await Promise.all([
        json<Models>('models.json'), json<EffectLooks>('effects.json'), json<Words>('words.json'),
        json<{ skillNames: Record<string, string> }>('/api/presets'),
      ]);
      this.stage = new FightStage(
        this.canvas().nativeElement, this.board().nativeElement, theme, models, looks, words);
      const fight = await json<Fight>('/api/battle', { build: 'fighter-aoe', stage: 5, preset: 'swarm', seed: 4 });
      await this.stage.show(fight, presets.skillNames);
      const stage = this.stage;
      let t = stage.start;
      let last = performance.now();
      const step = (now: number) => {
        t += Math.min(100, now - last);
        last = now;
        if (t > stage.end) t = stage.start;
        stage.resize();
        stage.draw(t);
        this.frame = requestAnimationFrame(step);
      };
      this.frame = requestAnimationFrame(step);
    } catch (error) {
      console.error(error);
      this.problem.set(error instanceof Error ? error.message : String(error));
    }
  }

  ngOnDestroy(): void {
    cancelAnimationFrame(this.frame);
    this.stage?.dispose();
  }
}
