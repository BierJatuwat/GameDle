// The tab for making items. It edits an item in the shape of its files: a definition and the numbers beside it.
// Every check, warning, description and sum is the server's; nothing here works out what a fight would do.

import { may, why } from './who.js';
import { formulaPanel } from './formula.js';

const el = (tag, props = {}, ...children) => {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (key.startsWith('data-') || key.startsWith('aria-')) node.setAttribute(key, value);
    else node[key] = value;
  }
  node.append(...children.flat().filter((c) => c !== null && c !== undefined && c !== false));
  return node;
};
const span = (className, textContent) => el('span', { className, textContent });
const button = (label, onclick, props = {}) => el('button', { type: 'button', onclick, ...props }, label);
const copy = (value) => JSON.parse(JSON.stringify(value));

const STATUS = { live: 'ใช้จริง', draft: 'ร่าง', retired: 'ปลดระวาง' };
const ACTIONS = { publish: 'เผยแพร่', edit: 'แก้', retire: 'ปลดระวาง', revert: 'ย้อน' };
const GROUPS = [['normal', 'ปกติ'], ['rare', 'หายาก']];
const ROLLS = [[0, 'ต่ำสุด'], [5000, 'กลาง'], [9999, 'สูงสุด']];
// How a number is shown and typed: shares in percent, times in seconds.
const UNITS = { bp: [100, '%'], ms: [1000, 'วิ'] };

let data = null; // { gm, items, catalogue }
let item = null; // { definition, numbers: [{ owner, param, base, perLevel, unit }] }, owner '' is the item itself
let stored = { revision: '', draftRevision: '', history: [], saved: '' };
let check = null;
const list = { search: '', status: '' };
const shown = { roll: 5000, tier: 3 };
let root = null;
let panes = null;
let panel = null;
let asked = 0;
let timer;

async function api(url, options = {}) {
  const response = await fetch(url, {
    ...options,
    headers: { 'Content-Type': 'application/json', 'X-GM': '1' },
    body: options.body && JSON.stringify(options.body),
  });
  const body = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(body.error || response.statusText);
  return body;
}

const say = (text, bad = false) => {
  panes.message.textContent = text;
  panes.message.className = bad ? 'why' : 'muted';
};

// ---- between the page's shape and the files' ----

function toDraft() {
  const id = item.definition.id;
  return {
    definition: item.definition,
    numbers: item.numbers.map((n) => ({
      id: n.owner ? `${id}/${n.owner}` : id, param: n.param, base: n.base, perLevel: n.perLevel, unit: n.unit,
    })),
  };
}

function fromDraft(draft) {
  return {
    definition: copy(draft.definition),
    numbers: draft.numbers.map((n) => ({ ...n, owner: n.id.includes('/') ? n.id.slice(n.id.indexOf('/') + 1) : '' })),
  };
}

const state = () => JSON.stringify(item && toDraft());
const dirty = () => item !== null && state() !== stored.saved;
const published = () => stored.revision !== '';
// Sets and unique items are shaped in the data itself: here only their numbers and words change.
const fixed = () => published() && item.definition.kind !== 'common';
const find = (owner, param) => item.numbers.find((n) => n.owner === owner && n.param === param);
const drop = (owner, param) => {
  item.numbers = item.numbers.filter((n) => !(n.owner === owner && (param === undefined || n.param === param)));
};

// ---- dialogs ----

function confirmThen(title, lines, label, run, note = false) {
  const text = el('input', { type: 'text', placeholder: 'หมายเหตุ (ไม่ใส่ก็ได้)' });
  const dialog = el('dialog', { className: 'maker-ask' },
    el('h3', { textContent: title }),
    el('ul', {}, lines.map((line) => el('li', { textContent: line }))),
    note && text,
    el('div', { className: 'actions' },
      button(label, () => { dialog.close(); run(text.value); }, { className: 'primary' }),
      button('ยกเลิก', () => dialog.close())));
  dialog.addEventListener('close', () => dialog.remove());
  document.body.append(dialog);
  dialog.showModal();
}

function leaving(run) {
  if (!dirty()) run();
  else confirmThen('ยังไม่ได้บันทึก', ['สิ่งที่แก้ไว้บนหน้านี้จะหาย'], 'ทิ้งการแก้', run);
}

// ---- loading and saving ----

async function refresh() {
  data = await api('/api/workshop');
  renderList();
}

async function open(id) {
  const found = await api(`/api/workshop/items/${encodeURIComponent(id)}`);
  const retired = data.items.find((i) => i.id === id)?.status === 'retired';
  const source = found.draft?.item ?? found.live ?? (retired ? found.history.at(-1)?.before : null);
  item = source && fromDraft(source);
  stored = { revision: found.revision, draftRevision: found.draft?.revision ?? '', history: found.history, retired, saved: state() };
  if (found.draft) say(`กำลังแก้ร่างที่ ${found.draft.by} บันทึกเมื่อ ${found.draft.at}`);
  else say(retired ? 'ไอเทมนี้ปลดระวางแล้ว' : '');
  render();
}

function start(source) {
  item = source;
  stored = { revision: '', draftRevision: '', history: [], saved: '' };
  say('ยังไม่ได้บันทึก');
  render();
}

function freeId(base) {
  let id = base;
  for (let n = 2; data.items.some((i) => i.id === id); n++) id = `${base}-${n}`;
  return id;
}

const blank = () => start({
  definition: { id: freeId('new-item'), name: 'ไอเทมใหม่', description: '', kind: 'common', slot: data.catalogue.slots[0].id, base: [], rows: [] },
  numbers: [],
});

function duplicate() {
  const next = copy(item);
  next.definition.id = freeId(`${next.definition.id}-copy`);
  next.definition.name += ' (สำเนา)';
  // A copy is a new item, and a new item is a common one.
  next.definition.kind = 'common';
  delete next.definition.set;
  delete next.definition.powers;
  start(next);
}

async function act(run) {
  try {
    await run();
  } catch (error) {
    say(error.message, true);
  }
}

const saveDraft = () => act(async () => {
  const answer = await api('/api/workshop/drafts', { method: 'PUT', body: { ...toDraft(), revision: stored.draftRevision } });
  stored.draftRevision = answer.revision;
  stored.saved = state();
  await refresh();
  render();
  say('บันทึกร่างแล้ว ยังไม่มีผลในเกม');
});

const deleteDraft = () => confirmThen('ลบร่างนี้', ['ไอเทมที่ใช้จริงอยู่ไม่เปลี่ยน'], 'ลบร่าง', () => act(async () => {
  const id = item.definition.id;
  await api(`/api/workshop/drafts/${encodeURIComponent(id)}?revision=${stored.draftRevision}`, { method: 'DELETE' });
  await refresh();
  if (published()) await open(id);
  else { item = null; render(); }
  say('ลบร่างแล้ว');
}));

const publish = () => act(async () => {
  const result = await api('/api/workshop/check', { method: 'POST', body: toDraft() });
  if (result.errors.length) {
    check = result;
    renderCard();
    say('ยังมีข้อผิด ใช้จริงไม่ได้', true);
    return;
  }
  const lines = [...result.changes, ...result.warnings.map((w) => `คำเตือน: ${w}`), await lastCheck()];
  if (published()) lines.push('ไอเทมนี้ใช้จริงอยู่: คนที่ถือเก็บตำแหน่งสุ่มไว้ ค่าบนชิ้นของเขาจะเปลี่ยนตามทันที');
  else lines.push('ใช้จริงแล้วลบไม่ได้ ทำได้แค่ปลดระวาง และ id จะเปลี่ยนไม่ได้');
  confirmThen(`ใช้จริง: ${item.definition.name}`, lines, 'ใช้จริง', (note) => act(async () => {
    const id = item.definition.id;
    await api('/api/workshop/publish', { method: 'POST', body: { ...toDraft(), revision: stored.revision, note } });
    await refresh();
    await open(id);
    say('ใช้จริงแล้ว หน้าอื่นโหลดใหม่จะเห็น');
  }), true);
});

const retire = () => confirmThen(`ปลดระวาง: ${item.definition.name}`,
  ['ไอเทมออกจากเกม และ id นี้ใช้ซ้ำไม่ได้อีก', 'ย้อนกลับจากหน้านี้ไม่ได้'], 'ปลดระวาง', (note) => act(async () => {
    const id = item.definition.id;
    await api(`/api/workshop/retire/${encodeURIComponent(id)}`, { method: 'POST', body: { revision: stored.revision, note } });
    await refresh();
    await open(id);
    say('ปลดระวางแล้ว');
  }), true);

const revert = (entry) => confirmThen('ย้อนการแก้', [`ไอเทมจะกลับไปเป็นก่อนการแก้เมื่อ ${stored.history[entry].at}`], 'ย้อน', () => act(async () => {
  const id = item.definition.id;
  await api(`/api/workshop/revert/${encodeURIComponent(id)}`, { method: 'POST', body: { entry, revision: stored.revision } });
  await refresh();
  await open(id);
  say('ย้อนแล้ว');
}));

// ---- the item on a character ----

const worn = () => {
  try { return JSON.parse(localStorage.getItem('build') ?? 'null'); } catch { return null; }
};

function position() {
  const slot = item.definition.slot;
  return slot.startsWith('accessory') ? `${slot}:1` : slot;
}

function piece() {
  const d = item.definition;
  const rows = d.kind === 'common' ? d.rows.slice(0, shown.tier) : d.rows;
  return {
    item: d.id,
    tier: d.kind === 'common' ? rows.length : 0,
    base: d.base.map(() => shown.roll),
    rows: rows.map((r) => ({ row: r.id, position: shown.roll })),
  };
}

function compare() {
  const build = worn();
  if (!build || !item || stored.retired) return;
  const equipment = { ...(build.equipment ?? {}) };
  delete equipment[position()];
  panel.show({ build: { ...build, equipment }, position: position(), piece: piece(), draft: toDraft() });
}

function tryFight() {
  const build = worn();
  if (!build) return say('ยังไม่มี build: เปิดหน้าจัด Build แล้วจัดตัวละครก่อน', true);
  const equipment = { ...(build.equipment ?? {}) };
  delete equipment[position()];
  sessionStorage.setItem('fight', JSON.stringify({
    custom: { ...build, equipment }, stage: 5, preset: 'swarm', seed: 1,
    draft: { ...toDraft(), position: position(), piece: piece() },
  }));
  window.open('index.html#custom', '_blank');
  return undefined;
}

// ---- what it would do to the game ----

// The simulator measures the draft against the strongest builds found; the sentence shown is its own.
let checked = '';

const balanceLink = () => el('a', { href: 'play/?view=balance&tab=whatif', textContent: 'ดูรายละเอียดในแดชบอร์ด' });

const balanceSays = (...children) => panes.balance.replaceChildren(el('h3', { textContent: 'เช็กสมดุล' }), ...children);

const balanceCheck = async () => {
  const id = item.definition.id;
  checked = id;
  balanceSays(el('p', { className: 'muted', textContent: 'กำลังส่งให้ตัวจำลอง…' }));
  try {
    let run = await api('/api/balance/whatif', { method: 'POST', body: { size: 'quick', drafts: [toDraft()] } });
    while (checked === id && (run.status === 'queued' || run.status === 'running')) {
      balanceSays(el('p', { className: 'muted', textContent: run.status === 'queued' ? 'รอคิว…' : 'กำลังจำลอง…' }));
      await new Promise((done) => setTimeout(done, 2000));
      const all = await api('/api/balance/whatif');
      run = all.checks.find((c) => c.id === run.id) ?? { status: 'failed', message: 'ไม่พบรอบนี้แล้ว' };
    }
    if (checked !== id) return;
    if (run.status !== 'done') balanceSays(el('p', { className: 'why', textContent: run.message ?? 'เช็กไม่สำเร็จ' }));
    else {
      balanceSays(el('p', { textContent: run.summary ?? '' }),
        el('p', { className: 'muted', textContent: 'วัดกับ build ที่แรงที่สุดที่หาเจอ · เป็นคำเตือน ไม่ได้ห้ามใช้จริง' }),
        balanceLink());
    }
  } catch (error) {
    if (checked === id) balanceSays(el('p', { className: 'why', textContent: error.message }));
  }
};

// Said before publishing: what the latest check found, or that there is none.
async function lastCheck() {
  try {
    const { run, outdated } = await api('/api/balance/whatif/latest', { method: 'POST', body: toDraft() });
    if (!run || run.status !== 'done') return 'เช็กสมดุล: ยังไม่ได้เช็กชิ้นนี้';
    return `เช็กสมดุล${outdated ? ' (เป็นของร่างก่อนแก้)' : ''}${run.stale ? ' (ข้อมูลเกมเปลี่ยนไปแล้วหลังเช็ก)' : ''}: ${run.summary}`;
  } catch {
    return 'เช็กสมดุล: อ่านผลไม่ได้';
  }
}

// ---- the form ----

// Every change is checked again a moment after it is made.
function changed(redraw = true) {
  if (redraw) renderForm();
  renderTools();
  clearTimeout(timer);
  const turn = ++asked;
  timer = setTimeout(async () => {
    try {
      const result = await api('/api/workshop/check', { method: 'POST', body: toDraft() });
      if (turn !== asked) return;
      check = result;
      renderCard();
      relabel();
      compare();
    } catch (error) {
      if (turn === asked) say(error.message, true);
    }
  }, 150);
}

// The words for each line come with the check; they are put in without redrawing what is being typed in.
function relabel() {
  for (const node of panes.form.querySelectorAll('[data-words]')) {
    const [list, i] = node.dataset.words.split(':');
    if (check?.[list][i]) node.textContent = check[list][i];
  }
}

function select(options, value, onchange, label, disabled = fixed()) {
  const node = el('select', { ariaLabel: label, disabled });
  for (const [id, text] of options) node.append(new Option(text, id, false, id === value));
  node.addEventListener('change', () => onchange(node.value));
  return node;
}

function text(label, value, onchange, props = {}) {
  const input = el(props.rows ? 'textarea' : 'input', { value, ...props });
  input.addEventListener('input', () => { onchange(input.value); changed(false); });
  return el('label', {}, span('', label), input);
}

/** One number of the item, typed as a player reads it. */
function number(entry, label) {
  if (!entry) return null;
  const [per, unit] = UNITS[entry.unit] ?? [1, ''];
  const input = el('input', { type: 'number', step: 'any', value: entry.base / per, ariaLabel: label });
  input.addEventListener('input', () => {
    if (input.value === '' || Number.isNaN(Number(input.value))) return;
    entry.base = Math.round(Number(input.value) * per);
    changed(false);
  });
  return el('label', { className: 'maker-number' }, span('', label), input, unit && span('muted', unit));
}

const added = (owner, param, base, unit = 'flat') => item.numbers.push({ owner, param, base, perLevel: null, unit });

function requirements() {
  const d = item.definition;
  const requires = d.requires ?? {};
  const free = data.catalogue.stats.filter((s) => !requires[s]);
  return el('fieldset', {}, el('legend', { textContent: 'ต้องมี stat' }),
    Object.keys(requires).map((stat) => el('div', { className: 'maker-line' },
      number(find('', `requires.${stat}`), stat.toUpperCase()),
      !fixed() && button('ลบ', () => {
        delete requires[stat];
        drop('', `requires.${stat}`);
        if (!Object.keys(requires).length) delete d.requires;
        changed();
      }, { className: 'mini' }))),
    !fixed() && free.length > 0 && select([['', '+ เพิ่มข้อกำหนด'], ...free.map((s) => [s, s.toUpperCase()])], '', (stat) => {
      d.requires = { ...requires, [stat]: { $bal: `requires.${stat}` } };
      added('', `requires.${stat}`, 1);
      changed();
    }, 'เพิ่มข้อกำหนด'));
}

function baseLines() {
  const d = item.definition;
  const free = data.catalogue.base.filter((t) => !d.base.some((e) => e.type === t.effect.type && e.stat === t.effect.stat));
  return el('fieldset', {}, el('legend', { textContent: 'ค่าพื้นฐาน' }),
    d.base.map((effect, i) => {
      const param = effect.value?.$bal;
      return el('div', { className: 'maker-line' },
        el('span', { className: 'maker-what', textContent: check?.base[i] ?? effect.stat ?? effect.type, 'data-words': `base:${i}` }),
        number(find('', param), 'ค่า'),
        !fixed() && button('ลบ', () => { d.base.splice(i, 1); drop('', param); changed(); }, { className: 'mini' }));
    }),
    !fixed() && select([['', '+ เพิ่มค่าพื้นฐาน'], ...free.map((t) => [t.key, t.label.replace(/[+-]?[\d.]+%?( ms)?$/, '')])], '', (key) => {
      const template = free.find((t) => t.key === key);
      d.base.push(copy(template.effect));
      item.numbers.push(...template.numbers.map((n) => ({ ...n, owner: '' })));
      changed();
    }, 'เพิ่มค่าพื้นฐาน'));
}

function addRow(key) {
  const d = item.definition;
  const template = data.catalogue.rows.find((t) => t.key === key);
  let id = template.rowId;
  for (let n = 2; d.rows.some((r) => r.id === id); n++) id = `${template.rowId}-${n}`;
  d.rows.push({ ...copy(template.effect), id });
  item.numbers.push(...template.numbers.map((n) => ({ ...n, owner: id })));
  changed();
}

// "When this happens, with that condition, a chance to cast a skill": read and written as one sentence.
function sentence(row) {
  const effect = row.effect;
  const cast = effect.effects[0];
  const cooldown = effect.internalCooldownMs?.$bal;
  const condition = effect.filter?.all?.[0] ?? '';
  // Only "one tag" is composed here; anything richer is shown in the line's words and left alone.
  const rich = effect.filter && (Object.keys(effect.filter).join() !== 'all' || effect.filter.all.length !== 1);
  const names = (list) => list.map((x) => [x.id, x.name]);
  const level = el('input', { type: 'number', min: 1, max: 20, value: cast.level, disabled: fixed(), ariaLabel: 'เลเวลของสกิล' });
  level.addEventListener('input', () => { if (Number(level.value) >= 1) { cast.level = Math.round(Number(level.value)); changed(false); } });
  return el('div', { className: 'maker-sentence' },
    span('', 'เมื่อ'), select(names(data.catalogue.events), effect.on, (v) => { effect.on = v; changed(false); }, 'เหตุการณ์'),
    span('', 'เงื่อนไข'), rich ? span('muted', 'หลายข้อ (เก็บไว้ตามเดิม)')
      : select([['', 'ไม่มี'], ...names(data.catalogue.tags)], condition, (v) => {
        if (v) effect.filter = { all: [v] };
        else delete effect.filter;
        changed(false);
      }, 'เงื่อนไข'),
    number(find(row.id, 'min'), 'โอกาสต่ำสุด'), number(find(row.id, 'max'), 'สูงสุด'), number(find(row.id, 'step'), 'ขั้น'),
    span('', 'ปล่อย'), select(names(data.catalogue.skills), cast.skill, (v) => { cast.skill = v; changed(false); }, 'สกิล'),
    el('label', { className: 'maker-number' }, span('', 'Lv'), level),
    cooldown ? number(find(row.id, cooldown), 'พัก')
      : !fixed() && button('+ เวลาพัก', () => {
        effect.internalCooldownMs = { $bal: 'proc.cooldown' };
        added(row.id, 'proc.cooldown', 3000, 'ms');
        changed();
      }, { className: 'mini' }),
    cooldown && !fixed() && button('ไม่พัก', () => { delete effect.internalCooldownMs; drop(row.id, cooldown); changed(); }, { className: 'mini' }));
}

function rowLine(row, i) {
  const d = item.definition;
  const effect = row.effect;
  const cast = effect.type === 'trigger' && effect.effects?.length === 1 && effect.effects[0].type === 'castSkill';
  const rest = item.numbers.filter((n) => n.owner === row.id && !['min', 'max', 'step'].includes(n.param));
  return el('div', { className: `maker-row ${row.group}` },
    el('div', { className: 'maker-line' },
      el('span', { className: 'maker-what', textContent: check?.rows[i] ?? `${effect.type} ${effect.stat ?? effect.skill ?? ''}`, 'data-words': `rows:${i}` }),
      select(GROUPS, row.group, (v) => { row.group = v; changed(); }, 'กลุ่มของแถว'),
      !fixed() && button('ลบ', () => { d.rows.splice(i, 1); drop(row.id); changed(); }, { className: 'mini' })),
    cast ? sentence(row) : el('div', { className: 'maker-line' },
      effect.type === 'skillLevel' && effect.skill
        && select(data.catalogue.skills.map((s) => [s.id, s.name]), effect.skill, (v) => { effect.skill = v; changed(); }, 'สกิลที่เพิ่มเลเวล'),
      number(find(row.id, 'min'), 'ต่ำสุด'), number(find(row.id, 'max'), 'สูงสุด'), number(find(row.id, 'step'), 'ขั้น'),
      // Numbers of an effect this page does not compose are still shown, and kept as they are.
      rest.map((n) => number(n, n.param))));
}

function renderForm() {
  if (!item) {
    panes.form.replaceChildren(el('p', { className: 'muted', textContent: 'เลือกไอเทมทางซ้าย หรือกด “สร้างใหม่”' }));
    return;
  }
  const d = item.definition;
  const lock = stored.retired;
  const slot = select(data.catalogue.slots.map((s) => [s.id, s.name]), d.slot, (v) => { d.slot = v; changed(); }, 'ช่องที่ใส่');
  const weapon = select([['', 'ไม่ใช่อาวุธ'], ...data.catalogue.weapons.map((w) => [w.id, w.name])], d.weapon ?? '', (v) => {
    if (v) d.weapon = v;
    else delete d.weapon;
    changed();
  }, 'ชนิดอาวุธ');
  panes.form.replaceChildren(el('fieldset', { disabled: lock || !data.gm, className: 'maker-form' },
    fixed() && el('p', { className: 'muted', textContent: 'ไอเทมชุดและเอกลักษณ์แก้ได้เฉพาะตัวเลขกับข้อความ เอฟเฟกต์เฉพาะตัวถูกเก็บไว้ตามเดิม' }),
    text('id (ภาษาอังกฤษ)', d.id, (v) => { d.id = v.trim(); }, { disabled: published() || stored.draftRevision !== '' }),
    text('ชื่อ', d.name, (v) => { d.name = v; }),
    text('คำบรรยาย', d.description ?? '', (v) => { d.description = v; }, { rows: 2 }),
    el('label', {}, span('', 'ช่อง'), slot),
    el('label', {}, span('', 'อาวุธ'), weapon),
    requirements(),
    baseLines(),
    el('fieldset', {}, el('legend', { textContent: `แถวพิเศษ (${d.rows.length})` }),
      d.rows.map(rowLine),
      !fixed() && select([['', '+ เพิ่มแถว'], ...data.catalogue.rows.map((t) => [t.key, t.label])], '', addRow, 'เพิ่มแถว'))));
}

// ---- beside the form ----

function renderCard() {
  if (!item) {
    panes.card.replaceChildren();
    return;
  }
  const block = (title, lines, className) => lines?.length > 0
    && el('div', { className }, el('b', { textContent: title }), el('ul', {}, lines.map((line) => el('li', { textContent: line }))));
  panes.card.replaceChildren(el('div', { className: 'maker-card' },
    el('h3', { textContent: item.definition.name }),
    el('p', { className: 'muted', textContent: item.definition.description ?? '' }),
    block('พื้นฐาน', check?.base), block('แถวที่ออกได้', check?.rows),
    block('ข้อผิด (ต้องแก้ก่อนใช้จริง)', check?.errors, 'why'),
    block('คำเตือน (ใช้จริงได้)', check?.warnings, 'warned-list')));
}

function renderTools() {
  if (!item) {
    panes.tools.replaceChildren();
    panes.history.replaceChildren();
    return;
  }
  const can = data.gm && !stored.retired;
  // A check of another item says nothing about this one.
  if (checked !== item.definition.id) panes.balance.replaceChildren();
  panes.tools.replaceChildren(...[
    button('บันทึกร่าง', saveDraft, { disabled: !can }),
    button('ใช้จริง', publish, { disabled: !can || !may('gm'), title: why('gm'), className: 'primary' }),
    button('ลองสู้', tryFight, { disabled: stored.retired }),
    button('เช็กสมดุล', balanceCheck, { disabled: stored.retired }),
    button('คัดลอกเป็นชิ้นใหม่', () => leaving(duplicate), { disabled: !data.gm }),
    stored.draftRevision !== '' && button('ลบร่าง', deleteDraft, { disabled: !data.gm }),
    published() && button('ปลดระวาง', retire, { disabled: !can || !may('owner'), title: why('owner'), className: 'danger' }),
    dirty() && span('muted', 'มีการแก้ที่ยังไม่บันทึก'),
  ].filter(Boolean));
  panes.history.replaceChildren(...(stored.history.length ? [el('h3', { textContent: 'ประวัติ' }),
    el('ul', {}, stored.history.map((h, i) => el('li', {},
      span('', `${h.at} ${h.by}: ${ACTIONS[h.action] ?? h.action}${h.note ? ` — ${h.note}` : ''} `),
      h.before && can && button('ย้อนก่อนการแก้นี้', () => revert(i), { className: 'mini', disabled: !may('owner'), title: why('owner') }))).reverse())] : []));
}

function renderList() {
  const found = data.items.filter((i) => (!list.status || i.status === list.status || (list.status === 'draft' && i.hasDraft))
    && `${i.name} ${i.id}`.toLowerCase().includes(list.search.toLowerCase()));
  panes.count.textContent = `${found.length} ชิ้น`;
  panes.items.replaceChildren(...found.map((i) => el('li', {}, button(
    `${i.name} · ${STATUS[i.status]}${i.status === 'live' && i.hasDraft ? ' (มีร่าง)' : ''}`,
    () => leaving(() => act(() => open(i.id))),
    { className: item?.definition.id === i.id ? 'on' : '', title: i.id }))));
}

function renderView() {
  const rolls = ROLLS.map(([value, label]) => button(label, () => { shown.roll = value; renderView(); compare(); },
    { className: shown.roll === value ? 'on mini' : 'mini' }));
  const tier = select(data.catalogue.tiers.map((t) => [String(t), `${t} แถว`]), String(shown.tier),
    (v) => { shown.tier = Number(v); compare(); }, 'จำนวนแถว', false);
  panes.view.replaceChildren(span('muted', 'ค่าที่สุ่มได้ที่ใช้เทียบ '), ...rolls, tier);
}

function render() {
  check = null;
  renderForm();
  renderCard();
  renderList();
  renderTools();
  panes.formula.hidden = !item || stored.retired;
  if (item && !stored.retired) changed(false);
}

/** Puts the tab into an element the first time, and leaves it as it was after that. */
export async function itemMaker(into) {
  if (root) return;
  root = into;
  const search = el('input', { type: 'search', placeholder: 'ค้นชื่อหรือ id', ariaLabel: 'ค้นไอเทม' });
  search.addEventListener('input', () => { list.search = search.value; renderList(); });
  const status = select([['', 'ทุกสถานะ'], ...Object.entries(STATUS)], '', (v) => { list.status = v; renderList(); }, 'สถานะ', false);
  panes = {
    message: el('p', { className: 'muted', role: 'status' }),
    items: el('ul', { className: 'maker-items' }),
    count: span('muted', ''),
    form: el('section'),
    tools: el('div', { className: 'actions' }),
    card: el('div'),
    view: el('div', { className: 'maker-view' }),
    balance: el('div', { role: 'status' }),
    formula: el('div'),
    history: el('div'),
  };
  const create = button('สร้างใหม่', () => leaving(blank), { className: 'primary' });
  root.append(
    el('aside', {}, create, search, status, panes.count, panes.items),
    el('section', {}, panes.message, panes.tools, panes.form),
    el('section', {}, panes.card, panes.view, panes.balance, panes.formula, panes.history));
  panel = formulaPanel(panes.formula);
  window.addEventListener('beforeunload', (e) => { if (dirty()) e.preventDefault(); });
  await act(refresh);
  if (!data) return;
  create.disabled = !data.gm;
  if (!data.gm) say('อ่านอย่างเดียว: เริ่มโปรแกรมด้วย --gm --content <data/content/stages ของ repo> จึงจะสร้างหรือแก้ได้');
  renderView();
  render();
}
