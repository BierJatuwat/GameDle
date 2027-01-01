// The glossary page: every word of the game by category, searchable, each with a link of its own (#id).

const $ = (id) => document.getElementById(id);
const node = (tag, props = {}, ...children) => {
  const made = Object.assign(document.createElement(tag), props);
  made.append(...children);
  return made;
};

const page = await fetch('/api/glossary').then((r) => r.json());
let category = '';

const matches = (term, asked) => [term.name, ...term.aliases, term.summary, term.detail]
  .some((text) => text.toLowerCase().includes(asked));

function card(term) {
  return node('article', { id: term.id },
    node('h3', {}, node('a', { href: `#${term.id}`, textContent: term.name })),
    node('p', { textContent: term.summary }),
    node('p', { className: 'muted', textContent: term.detail }));
}

function draw() {
  const asked = $('search').value.trim().toLowerCase();
  const found = page.terms.filter((t) => (!category || t.category === category) && (!asked || matches(t, asked)));
  $('count').textContent = `${found.length} คำ`;
  $('categories').replaceChildren(...[{ id: '', name: 'ทั้งหมด' }, ...page.categories].map((c) => node('button', {
    type: 'button', textContent: c.name, className: c.id === category ? 'on' : '', ariaPressed: String(c.id === category),
    onclick: () => { category = c.id; draw(); },
  })));
  $('terms').replaceChildren(...page.categories.flatMap((c) => {
    const here = found.filter((t) => t.category === c.id);
    return here.length ? [node('h2', { textContent: c.name }), ...here.map(card)] : [];
  }));
}

// A link to one word shows it whatever was being looked at.
function go() {
  const id = decodeURIComponent(location.hash.slice(1));
  if (!id) return;
  category = '';
  $('search').value = '';
  draw();
  // The browser only marks a target that was there when it followed the link.
  location.replace(`#${id}`);
  document.getElementById(id)?.scrollIntoView();
}

$('search').addEventListener('input', draw);
addEventListener('hashchange', () => {
  if (!document.getElementById(location.hash.slice(1))) go();
});
draw();
go();
