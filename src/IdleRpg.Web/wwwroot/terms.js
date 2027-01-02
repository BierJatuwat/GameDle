// The words of the game that a text may carry: each is underlined with dots and explains itself. The words and
// their numbers come from the server. Texts are shown as text only; nothing of them is read as HTML.

import { explain } from './popover.js';

const page = await fetch('/api/glossary').then((r) => r.json()).catch(() => ({ categories: [], terms: [] }));

// What is looked for in a text: names and other spellings, the longest first so that a longer word wins.
// The words of the balance dashboard are said by its own marks, and are not underlined in texts of the game.
const words = page.terms
  .filter((term) => term.category !== 'report')
  .flatMap((term) => [term.name, ...term.aliases].map((word) => ({ word, term })))
  .sort((a, b) => b.word.length - a.word.length);
const latin = /[A-Za-z]/;

// A Latin word must stand alone; Thai is written without spaces and cannot be held to that.
const alone = (text, at, word) => !latin.test(word)
  || (!latin.test(text[at - 1] ?? '') && !latin.test(text[at + word.length] ?? ''));

const box = (term) => () => {
  const node = (tag, textContent) => Object.assign(document.createElement(tag), { textContent });
  const more = node('a', 'เปิดในอภิธานศัพท์');
  more.href = `glossary.html#${term.id}`;
  return [node('h4', term.name), node('p', term.summary), node('p', term.detail), more];
};

function button(term, textContent) {
  const node = Object.assign(document.createElement('button'), { type: 'button', className: 'term', textContent });
  return explain(node, box(term));
}

/** The text as nodes, with the first mention of each word made a term. */
export function linked(text) {
  const out = [];
  const used = new Set();
  let from = 0;
  for (let at = 0; at < text.length; at++) {
    const hit = words.find(({ word, term }) => !used.has(term.id) && text.startsWith(word, at) && alone(text, at, word));
    if (!hit) continue;
    if (at > from) out.push(text.slice(from, at));
    out.push(button(hit.term, hit.word));
    used.add(hit.term.id);
    from = at + hit.word.length;
    at = from - 1;
  }
  if (from < text.length) out.push(text.slice(from));
  return out;
}

/** The terms for these things, as "use:champion" or "gauge:momentum", for a list beside buttons. */
export const termsFor = (covers) => covers
  .map((cover) => page.terms.find((t) => t.covers.includes(cover)))
  .filter(Boolean)
  .map((term) => button(term, term.name));

export const glossary = page;
