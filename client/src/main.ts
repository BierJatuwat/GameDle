import { bootstrapApplication } from '@angular/platform-browser';

// Fights are watched on the replay page, which uses the board alone (ui/board.ts). This app has the page for
// looking at one skill's effect at a time, at /play/?view=effects, and the balance dashboard at
// /play/?view=balance. Each is fetched only when it is asked for, so that the graphs cost the others nothing.
const page = new URLSearchParams(location.search).get('view') === 'balance'
  ? import('./app/balance/balance.component').then((m) => m.BalanceComponent)
  : import('./app/effect-viewer.component').then((m) => m.EffectViewerComponent);
page.then((component) => bootstrapApplication(component)).catch((error) => console.error(error));
