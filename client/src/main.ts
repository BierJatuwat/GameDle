import { bootstrapApplication } from '@angular/platform-browser';
import { EffectViewerComponent } from './app/effect-viewer.component';

// Fights are watched on the replay page, which uses the board alone (ui/board.ts). This is the page for
// looking at one skill's effect at a time, at /play/?view=effects.
bootstrapApplication(EffectViewerComponent).catch((error) => console.error(error));
