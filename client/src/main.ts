import { bootstrapApplication } from '@angular/platform-browser';
import { AppComponent } from './app/app.component';
import { EffectViewerComponent } from './app/effect-viewer.component';

// The page for looking at one skill's effect at a time is the same page asked for differently.
const effects = new URLSearchParams(location.search).get('view') === 'effects';
bootstrapApplication(effects ? EffectViewerComponent : AppComponent).catch((error) => console.error(error));
