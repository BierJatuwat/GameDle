// The one place that answers which theme a fight is shown in, and loads it. Everything else takes the
// colours and props it is handed. A campaign may one day pick its own; for now there is one.

import type { Theme } from '../scene/theme';

export function themeId(search: string, development: boolean): string {
  const asked = development ? new URLSearchParams(search).get('theme') : null;
  return asked && /^[a-z0-9-]+$/.test(asked) ? asked : 'tavern';
}

export async function loadTheme(id: string): Promise<Theme> {
  const response = await fetch(`themes/${id}/theme.json`);
  if (!response.ok) throw new Error(`no theme '${id}'`);
  const theme = (await response.json()) as Theme;
  for (const [name, value] of Object.entries(theme.ui)) document.documentElement.style.setProperty(name, value);
  return theme;
}
