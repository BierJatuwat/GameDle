// The item list. Everything it shows and filters by comes from /api/items: nothing here names an item,
// a slot, a kind or a weapon.

import { previewButton } from './preview.js';
import { linked } from './terms.js';

const $ = (id) => document.getElementById(id);
const STORE = 'build';
let data;
let wearable = null;
let seen = new Set(); // those with an effect to look at
const chosen = {}; // facet id -> Set of choice ids
const params = new URLSearchParams(location.search);
// Set when the build editor sent the player here to fill one position.
const pick = params.get('pick');

function el(tag, props = {}, ...children) {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children.filter((c) => c !== null && c !== undefined && c !== false));
  return node;
}

async function json(url, options) {
  const response = await fetch(url, options);
  const body = await response.json();
  if (!response.ok) throw new Error(body.error ?? response.statusText);
  return body;
}

const stored = () => {
  try { return JSON.parse(localStorage.getItem(STORE)); } catch { return null; }
};

// One filter is one facet, the words typed, or the wearable box; `skip` leaves one out.
function matches(item, skip) {
  const words = $('search').value.trim().toLowerCase();
  if (skip !== 'q' && words && !item.search.includes(words)) return false;
  if (skip !== 'wear' && $('wear').checked && wearable && !wearable.has(item.id)) return false;
  return Object.entries(chosen).every(([facet, ids]) =>
    facet === skip || !ids.size || (item.facets[facet] ?? []).some((id) => ids.has(id)));
}

const choiceName = (facet, id) => data.facets.find((f) => f.id === facet)?.choices.find((c) => c.id === id)?.name ?? id;

function writeUrl() {
  const next = new URLSearchParams();
  if ($('search').value) next.set('q', $('search').value);
  if ($('sort').value !== 'name') next.set('sort', $('sort').value);
  for (const [facet, ids] of Object.entries(chosen)) {
    for (const id of ids) next.append(facet, id);
  }
  if ($('wear').checked) next.set('wear', '1');
  if (pick) next.set('pick', pick);
  history.replaceState(null, '', next.size ? `?${next}` : location.pathname);
}

function renderFacets() {
  const open = new Set([...$('facets').querySelectorAll('details[open]')].map((d) => d.dataset.facet));
  $('facets').replaceChildren(...data.facets.map((facet) => {
    const pool = data.items.filter((i) => matches(i, facet.id));
    const mine = chosen[facet.id] ?? new Set();
    const group = el('details', { open: open.has(facet.id) || mine.size > 0 },
      el('summary', { textContent: mine.size ? `${facet.name} (${mine.size})` : facet.name }),
      ...facet.choices.map((choice) => {
        const count = pool.filter((i) => (i.facets[facet.id] ?? []).includes(choice.id)).length;
        const box = el('input', {
          type: 'checkbox', checked: mine.has(choice.id),
          onchange: () => {
            chosen[facet.id] ??= new Set();
            if (box.checked) chosen[facet.id].add(choice.id);
            else chosen[facet.id].delete(choice.id);
            render();
          },
        });
        return el('label', { className: count || box.checked ? '' : 'empty' }, box,
          el('span', { textContent: choice.name }), el('b', { textContent: count }));
      }));
    group.dataset.facet = facet.id;
    return group;
  }));
}

// Each kind gets its own colour by where it stands in the data.
const hue = (item) => {
  const kinds = data.facets.find((f) => f.id === 'kind').choices;
  return (210 + kinds.findIndex((k) => k.id === item.kind.id) * 137) % 360;
};

function rows(item) {
  const groups = [...new Set(item.rows.map((r) => r.group))];
  return groups.map((group) => {
    const here = item.rows.filter((r) => r.group === group);
    return el('div', { className: `rows ${group}` }, el('h4', { textContent: `แถว${here[0].groupName}` }),
      ...here.map((r) => el('p', {}, ...linked(r.text))));
  });
}

function body(item) {
  return [
    el('p', { className: 'muted' }, ...linked(item.description)),
    item.weapon && el('p', { className: 'muted', textContent: item.weapon }),
    el('p', { className: 'muted', textContent: item.requires.length ? `ต้องลง ${item.requires.join(', ')}` : 'ไม่มีเงื่อนไข' }),
    ...item.base.map((t) => el('p', { className: 'base' }, ...linked(t))),
    ...item.powers.map((t) => el('p', { className: 'power' }, ...linked(t))),
    ...rows(item),
  ];
}

function head(item, ...more) {
  return el('header', {},
    el('span', { className: 'kind', textContent: item.kind.name }),
    el('span', { className: 'muted', textContent: item.slot.name }), ...more);
}

async function choose(item) {
  const before = stored();
  const build = before ?? {};
  try {
    // A stored build this game cannot read is not written over.
    if (before) await json('/api/items/wearable', { method: 'POST', body: JSON.stringify(before) });
    const piece = await json(`/api/editor/roll?item=${encodeURIComponent(item.id)}&seed=${Date.now() % 1000000000}`);
    build.equipment = { ...(build.equipment ?? {}), [pick]: piece };
    localStorage.setItem(STORE, JSON.stringify(build));
    location.href = 'editor.html#items';
  } catch (error) {
    $('error').textContent = error.message;
  }
}

const pickButton = (item) => pick && el('button', { type: 'button', className: 'primary', textContent: 'เลือกชิ้นนี้', onclick: (e) => { e.stopPropagation(); choose(item); } });

const seeLink = (item) => seen.has(item.id) && el('a', {
  className: 'button see', href: `play/?view=effects&item=${encodeURIComponent(item.id)}`, target: '_blank', textContent: 'ดูเอฟเฟกต์',
  onclick: (e) => e.stopPropagation(),
});

function paint(node, item) {
  node.style.setProperty('--kind', `hsl(${hue(item)} 42% 68%)`);
  return node;
}

function open(item) {
  const set = item.set && el('div', { className: 'set' },
    el('h4', { textContent: `ชุด${item.set.name}` }),
    ...item.set.pieces.map((p) => el('button', {
      type: 'button', textContent: p.name, disabled: p.id === item.id,
      onclick: () => open(data.items.find((i) => i.id === p.id)),
    })),
    ...item.set.bonuses.map((b) => el('p', { textContent: `${b.count} ชิ้น: ${b.text.join(', ')}` })));
  $('detail').replaceChildren(paint(el('article', {},
    head(item),
    el('div', { className: 'named' },
      el('h3', { id: 'detailTitle', textContent: item.name }), previewButton('item', item.id, item.name)),
    ...body(item), set,
    el('form', { method: 'dialog' }, seeLink(item), pickButton(item), el('button', { textContent: 'ปิด' }))), item));
  if (!$('detail').open) $('detail').showModal();
}

function card(item) {
  return paint(el('article', { className: 'item', onclick: (e) => { if (!e.target.closest('button')) open(item); } },
    head(item),
    el('div', { className: 'named' },
      el('button', { type: 'button', className: 'name', textContent: item.name, onclick: () => open(item) }),
      previewButton('item', item.id, item.name)),
    ...body(item),
    item.set && el('p', { className: 'muted', textContent: `ชุด${item.set.name}` }),
    seeLink(item), pickButton(item)), item);
}

// Says which filters stand in the way, by trying the list without each one.
function nothing() {
  const active = [
    $('search').value.trim() && ['q', `คำค้น "${$('search').value.trim()}"`],
    $('wear').checked && ['wear', 'ตัวละครนี้ใส่ได้'],
    ...Object.entries(chosen).filter(([, ids]) => ids.size).map(([facet, ids]) =>
      [facet, `${data.facets.find((f) => f.id === facet)?.name}: ${[...ids].map((id) => choiceName(facet, id)).join(', ')}`]),
  ].filter(Boolean);
  const freeing = active.map(([id, label]) => [label, data.items.filter((i) => matches(i, id)).length]).filter(([, n]) => n);
  return el('div', { className: 'none' },
    el('p', { textContent: 'ไม่พบไอเทม' }),
    ...(freeing.length
      ? freeing.map(([label, n]) => el('p', { textContent: `เอา "${label}" ออก จะพบ ${n} ชิ้น` }))
      : [el('p', { textContent: active.length ? 'ตัวกรองหลายตัวรวมกันไม่ตรงกับชิ้นใด ลองล้างตัวกรอง' : 'ยังไม่มีไอเทมในเกม' })]));
}

function render() {
  const slots = data.facets.find((f) => f.id === 'slot')?.choices.map((c) => c.id) ?? [];
  const name = (a, b) => a.name.localeCompare(b.name, 'th');
  const by = {
    name,
    slot: (a, b) => slots.indexOf(a.slot.id) - slots.indexOf(b.slot.id) || name(a, b),
    need: (a, b) => a.requiredPoints - b.requiredPoints || name(a, b),
  }[$('sort').value] ?? name;
  const found = data.items.filter((i) => matches(i)).sort(by);
  renderFacets();
  $('count').textContent = `พบ ${found.length} จาก ${data.items.length} ชิ้น`;
  $('cards').replaceChildren(...(found.length ? found.map(card) : [nothing()]));
  writeUrl();
}

async function init() {
  const [items, demos] = await Promise.all([json('/api/items'), json('/api/item-demo').catch(() => [])]);
  data = items;
  seen = new Set(demos.filter((d) => !d.problem).map((d) => d.id));
  $('search').value = params.get('q') ?? '';
  $('sort').value = params.get('sort') ?? 'name';
  for (const facet of data.facets) {
    chosen[facet.id] = new Set(params.getAll(facet.id));
  }
  const build = stored();
  if (build) {
    try {
      wearable = new Set(await json(pick ? `/api/items/wearable?position=${encodeURIComponent(pick)}` : '/api/items/wearable', { method: 'POST', body: JSON.stringify(build) }));
    } catch {
      wearable = null;
    }
  }
  $('wearRow').hidden = !wearable;
  $('wear').checked = !!wearable && params.get('wear') === '1';
  // On a phone the filters start closed so the items are in sight.
  if (matchMedia('(max-width: 700px)').matches) $('side').open = false;
  $('search').addEventListener('input', render);
  $('sort').addEventListener('change', render);
  $('wear').addEventListener('change', render);
  $('clear').addEventListener('click', () => {
    $('search').value = '';
    $('wear').checked = false;
    for (const ids of Object.values(chosen)) ids.clear();
    render();
  });
  render();
}

init().catch((error) => { $('error').textContent = error.message; });
