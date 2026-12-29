// Whether to shake and flash less: as last chosen, or as the machine asks when nothing has been chosen.

export function calmFirst(): boolean {
  try {
    const kept = window.localStorage.getItem('calm');
    if (kept !== null) return kept === '1';
  } catch {
    // Nothing kept.
  }
  return matchMedia('(prefers-reduced-motion: reduce)').matches;
}

export function keepCalm(on: boolean): void {
  try {
    window.localStorage.setItem('calm', on ? '1' : '0');
  } catch {
    // Not kept; it still works until the page is closed.
  }
}
