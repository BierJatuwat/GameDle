// The words of the dashboard (task 53) are terms of the game's glossary, fetched once and shown in the same small
// box as everywhere else (popover.js). Nothing is written here that a page has to say.

export interface HelpTerm { id: string; name: string; summary: string; detail: string; covers: string[] }

let words: Promise<Map<string, HelpTerm>> | null = null;

export function helpWords(): Promise<Map<string, HelpTerm>> {
  words ??= fetch('/api/glossary')
    .then((r) => r.json())
    .then((page: { terms: HelpTerm[] }) => new Map(page.terms.map((t) => [t.id, t])))
    .catch(() => {
      // Asked again next time.
      words = null;
      return new Map<string, HelpTerm>();
    });
  return words;
}

type Explain = (node: Element, content: () => Node[]) => void;

/** The box of the other pages, loaded from where the web serves it. */
export async function explainer(): Promise<Explain> {
  const address = '/popover.js';
  return (await import(/* @vite-ignore */ address)).explain;
}
