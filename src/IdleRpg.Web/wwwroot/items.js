// The items page. The filters, their options and every line of text come from the server.
const $ = (id) => document.getElementById(id);
const params = new URLSearchParams(location.search);
// Set when the page was opened from a position of the build editor.
const pick = params.get('pick');
let data;
let wearable = null;
const chosen = new Map();

function el(tag, props = {}, ...children) {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children.filter(Boolean));
  return node;
}
const span = (className, textContent) => el('span', { className, textContent });

async function json(url, options) {
  const response = await fetch(url, options);
  const body = await response.json();
  if (!response.ok) throw new Error(body.error ?? response.statusText);
  return body;
}

// A filter left out of the test is how the counts and the empty message ask "what if".
function matches(item, skip) {
  const words = $('q').value.trim().toLowerCase().split(/\s+/).filter(Boolean);
  if (skip !== 'q' && !words.every((w) => item.search.includes(w))) return false;
  if (skip !== 'wear' && $('wear').checked && wearable && !wearable.has(item.id)) return false;
  return data.filters.every(({ key }) => {
    const wanted = chosen.get(key);
    return key === skip || !wanted.size || item.values[key].some((v) => wanted.has(v));
  });
}

function remember() {
  const next = new URLSearchParams();
  if (pick) next.set('pick', pick);
  if ($('q').value) next.set('q', $('q').value);
  if ($('sort').value !== 'name') next.set('sort', $('sort').value);
  if ($('wear').checked) next.set('wear', '1');
  for (const [key, values] of chosen) for (const value of values) next.append(key, value);
  history.replaceState(null, '', `${location.pathname}${next.size ? `?${next}` : ''}`);
}

function sorted(items) {
  const slots = data.filters.find((f) => f.key === 'slot').options.map((o) => o.id);
  const byName = (a, b) => a.name.localeCompare(b.name, 'th');
  const order = {
    name: byName,
    slot: (a, b) => slots.indexOf(a.values.slot[0]) - slots.indexOf(b.values.slot[0]) || byName(a, b),
    stat: (a, b) => a.required - b.required || byName(a, b),
  };
  return [...items].sort(order[$('sort').value] ?? byName);
}

// The colour follows the kind's place in the data, so a new kind gets one too.
const hue = (item) => {
  const kinds = data.filters.find((f) => f.key === 'kind').options.map((o) => o.id);
  return `kind-${kinds.indexOf(item.values.kind[0]) % 4}`;
};

const lines = (title, texts, className) => texts.length > 0
  && el('div', { className: `group ${className}` }, el('h4', { textContent: title }), ...texts.map((t) => el('p', { textContent: t })));

function body(item, full) {
  const set = item.set;
  return [
    el('header', {}, el('h3', { textContent: item.name, id: full ? 'detailName' : '' }), span(`tag ${hue(item)}`, item.kind)),
    el('p', { className: 'muted', textContent: [item.slot, item.weapon].filter(Boolean).join(' · ') }),
    el('p', { className: 'muted', textContent: item.requires.length ? `ต้องลง ${item.requires.join(', ')}` : 'ไม่ต้องใช้ stat' }),
    el('p', { className: 'muted', textContent: item.description }),
    lines('ค่าประจำตัว', item.base, 'base'),
    ...item.rows.map((g) => lines(`แถว${g.name}`, g.text, g.id)),
    lines('ผลพิเศษ', item.powers, 'power'),
    set && !full && el('p', { className: 'muted', textContent: `ชุด${set.name}` }),
    set && full && lines(`ชิ้นในชุด${set.name}`, set.pieces, 'set'),
    set && full && lines('โบนัสชุด', set.bonuses.map((b) => `${b.count} ชิ้น: ${b.text.join(', ')}`), 'set'),
    ...(full ? item.ownSkills.map((s) => lines(`สกิลเฉพาะ: ${s.name}`, [s.text], 'power')) : []),
  ].filter(Boolean);
}

function show(item) {
  $('detailBody').replaceChildren(...body(item, true));
  $('detail').showModal();
}

function card(item) {
  const node = el('article', { className: `entry ${hue(item)}` }, ...body(item, false));
  const actions = el('div', { className: 'actions' },
    el('button', { type: 'button', textContent: 'รายละเอียด', onclick: () => show(item) }),
    pick && item.values.slot[0] === pick.split(':')[0] && el('button', {
      type: 'button', className: 'primary', textContent: 'เลือกชิ้นนี้',
      onclick: () => {
        sessionStorage.setItem('pick', JSON.stringify({ key: pick, item: item.id }));
        location.href = 'editor.html';
      },
    }));
  node.append(actions);
  node.addEventListener('click', (e) => { if (!e.target.closest('button')) show(item); });
  return node;
}

function renderFilters() {
  for (const { key, options } of data.filters) {
    const pool = data.items.filter((i) => matches(i, key));
    for (const { id } of options) {
      const count = pool.filter((i) => i.values[key].includes(id)).length;
      const label = document.querySelector(`[data-filter="${key}"][data-option="${id}"]`);
      label.querySelector('small').textContent = count;
      label.classList.toggle('none', count === 0);
      label.querySelector('input').checked = chosen.get(key).has(id);
    }
    const picked = chosen.get(key).size;
    document.querySelector(`[data-count="${key}"]`).textContent = picked ? ` (${picked})` : '';
  }
}

// Which single filter, taken off, would bring results back.
function whyEmpty() {
  const active = [];
  if ($('q').value.trim()) active.push(['q', `คำค้น "${$('q').value.trim()}"`]);
  if ($('wear').checked) active.push(['wear', 'ตัวละครนี้ใส่ได้']);
  for (const { key, name, options } of data.filters) {
    const names = options.filter((o) => chosen.get(key).has(o.id)).map((o) => o.name);
    if (names.length) active.push([key, `${name}: ${names.join(', ')}`]);
  }
  const found = active
    .map(([key, label]) => [label, data.items.filter((i) => matches(i, key)).length])
    .filter(([, count]) => count > 0);
  return [
    el('p', { textContent: 'ไม่พบไอเทม' }),
    ...(found.length
      ? found.map(([label, count]) => el('p', { textContent: `เอา "${label}" ออก จะเจอ ${count} ชิ้น` }))
      : [el('p', { textContent: `ตัวกรองที่เลือกขัดกันหลายตัว: ${active.map(([, label]) => label).join(' · ')}` })]),
  ];
}

function render() {
  const items = sorted(data.items.filter((i) => matches(i)));
  $('list').replaceChildren(...items.map(card));
  $('count').textContent = `${items.length} จาก ${data.items.length} ชิ้น`;
  $('empty').replaceChildren(...(items.length ? [] : whyEmpty()));
  renderFilters();
  remember();
}

function countMark(key) {
  const mark = el('span');
  mark.dataset.count = key;
  return mark;
}

function buildFilters() {
  $('filters').replaceChildren(...data.filters.map(({ key, name, options }) => el('details', { open: chosen.get(key).size > 0 },
    el('summary', {}, name, countMark(key)),
    el('div', { className: 'options' }, ...options.map(({ id, name: label }) => {
      const box = el('input', {
        type: 'checkbox',
        onchange: () => {
          if (box.checked) chosen.get(key).add(id);
          else chosen.get(key).delete(id);
          render();
        },
      });
      const row = el('label', {}, box, span('', label), el('small'));
      row.dataset.filter = key;
      row.dataset.option = id;
      return row;
    })))));
}

async function init() {
  data = await json('/api/items');
  for (const { key } of data.filters) chosen.set(key, new Set(params.getAll(key)));
  if (pick) {
    const slot = pick.split(':')[0];
    if (!params.has('slot')) chosen.get('slot').add(slot);
    const name = data.filters.find((f) => f.key === 'slot').options.find((o) => o.id === slot)?.name ?? slot;
    $('picking').textContent = `กำลังเลือกไอเทมช่อง ${name}`;
  }
  $('q').value = params.get('q') ?? '';
  $('sort').value = params.get('sort') ?? 'name';
  // The build the editor keeps in this browser.
  const build = localStorage.getItem('build');
  if (build) {
    try {
      const query = pick ? `?position=${encodeURIComponent(pick)}` : '';
      wearable = new Set(await json(`/api/items/wearable${query}`, { method: 'POST', body: build }));
      $('wearBox').hidden = false;
      $('wear').checked = params.get('wear') === '1';
    } catch (error) {
      $('error').textContent = `ตรวจว่าตัวละครใส่ได้ไม่ได้: ${error.message}`;
    }
  }
  if (matchMedia('(max-width: 700px)').matches) $('filterBox').open = false;
  buildFilters();
  $('q').addEventListener('input', render);
  $('sort').addEventListener('change', render);
  $('wear').addEventListener('change', render);
  $('clear').addEventListener('click', () => {
    for (const values of chosen.values()) values.clear();
    $('q').value = '';
    $('wear').checked = false;
    render();
  });
  render();
}

init().catch((error) => { $('error').textContent = `โหลดหน้าไม่ได้: ${error.message}`; });
