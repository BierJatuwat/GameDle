import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';

// Every heading, choice and column of the report page says what it is (task 53).
const PAGES = ['balance', 'run-form', 'impact', 'build-modal']
  .map((name) => [name, readFileSync(new URL(`../src/app/balance/${name}.component.html`, import.meta.url), 'utf8')]);
const terms = (JSON.parse(readFileSync(
  new URL('../../data/definitions/glossary/glossary.json', import.meta.url), 'utf8')) as { terms: { id: string }[] })
  .terms.map((t) => t.id);

const all = (text: string, pattern: RegExp) => [...text.matchAll(pattern)].map((m) => m[0]);

describe('the marks of the report page', () => {
  it.each(PAGES)('%s: every heading, legend and column has one', (_, html) => {
    const things = all(html, /<(h1|h2|h3|h4|legend)\b[\s\S]*?<\/\1>/g)
      // A column named by the data, such as an enemy group, is told of by the heading of its table.
      .concat(all(html, /<th scope="col"[\s\S]*?<\/th>/g).filter((th) => !/>\s*(เลเวล )?\{\{ (p|l|h\.)/.test(th)));

    expect(things.filter((x) => !x.includes('<app-help-tip'))).toEqual([]);
  });

  it.each(PAGES)('%s: every field has one', (_, html) => {
    // A box to tick is one choice of a group, and the legend of the group says what the group is.
    const bare = [...html.matchAll(/<label(?![^>]*class="check")[\s\S]*?<\/label>(\s*<app-help-tip)?/g)]
      .filter((m) => !m[1] && !m[0].includes('type="checkbox"')).map((m) => m[0]);

    expect(bare).toEqual([]);
  });

  it.each(PAGES)('%s: every mark names a word the glossary has', (_, html) => {
    const named = [...html.matchAll(/<app-help-tip term="([^"]+)"/g)].map((m) => m[1]);

    expect(named.length).toBeGreaterThan(0);
    expect(named.filter((id) => !terms.includes(id))).toEqual([]);
  });
});
