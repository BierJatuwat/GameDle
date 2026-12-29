// The one place that answers which theme a fight is shown in, and loads it. Everything else takes the
// colours and props it is handed. A campaign may one day pick its own; for now there is one.

import type { Theme } from '../scene/theme';

export function themeId(search: string, development: boolean): string {
  const asked = development ? new URLSearchParams(search).get('theme') : null;
  return asked && /^[a-z0-9-]+$/.test(asked) ? asked : 'tavern';
}

/** `base` is where themes/ is. */
export async function loadTheme(id: string, base: string): Promise<Theme> {
  const response = await fetch(new URL(`themes/${id}/theme.json`, base));
  if (!response.ok) throw new Error(`no theme '${id}'`);
  return (await response.json()) as Theme;
}

/** Gives an element, and all in it, the theme's colours for text and panels. */
export function dress(element: HTMLElement, theme: Theme): void {
  for (const [name, value] of Object.entries(theme.ui)) element.style.setProperty(name, value);
}
