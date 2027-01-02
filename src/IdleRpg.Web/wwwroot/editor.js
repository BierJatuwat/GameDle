// The build editor. It holds the build exactly as the JSON file spells it and shows what the server
// says about it; every rule lives in the server.

import { previewButton } from './preview.js';
import { offer, shared } from './team.js';
import { buildCodes } from './codes.js';
import { groupHint, loadLooks, looks } from './looks.js';
import { formulaPanel } from './formula.js';
import { explain } from './popover.js';
import { follow, keepPlace, swap } from './swap.js';
import { linked, termsFor } from './terms.js';

const $ = (id) => document.getElementById(id);
const STORE = 'build';
let newer = false;
const FIRST = () => ({
  name: 'hero', classHistory: data ? [data.classes[0]] : [], currentJobLevel: 20, spentPoints: [], awakeChoices: {},
  subclasses: {}, loadout: [], ranks: {}, conditions: {}, startCell: { col: 3, row: 1 },
});

const CODES = {
  EMPTY_CLASS_HISTORY: 'ยังไม่มีคลาส', TOTAL_LEVEL_EXCEEDED: 'class level เกิน', INVALID_JOB_LEVEL: 'job level ผิด',
  UNKNOWN_SKILL: 'ไม่รู้จักสกิล', UNKNOWN_CLASS: 'ไม่รู้จักคลาส', WRONG_CLASS_POINTS: 'ใช้แต้มผิดคลาส',
  POINTS_EXCEEDED: 'ใช้แต้มเกิน', NOT_UNLOCKED: 'ยังไม่ปลดล็อก', LOWER_TIER_POINTS: 'แต้มใน tier ต่ำกว่ายังไม่ครบ', PREREQ_NOT_MET: 'เงื่อนไขก่อนหน้าไม่ครบ',
  ABOVE_CAP: 'เกินเพดาน', TOO_MANY_ACTIVE: 'ใส่สกิลเกิน', NOT_EQUIPPABLE: 'ใส่ไม่ได้', ELEMENT_MISSING: 'ยังไม่เลือกธาตุ',
  AWAKE_CHOICE_MISSING: 'ยังไม่เลือก awake', SUBCLASS_NOT_AVAILABLE: 'สายย่อยเกิน',
  TOO_MANY_GAUGE_USES: 'วิธีใช้ gauge เกิน', GAUGE_USE_NOT_AVAILABLE: 'วิธีใช้ gauge ใช้ไม่ได้',
  TOO_MANY_SECRETS: 'Magical Secrets เกิน', SECRET_NOT_ALLOWED: 'Magical Secrets ใช้ไม่ได้',
  STAT_POINTS_EXCEEDED: 'ใช้แต้ม stat เกิน', STAT_ABOVE_CAP: 'stat เกินเพดาน', STAT_NEGATIVE: 'stat ติดลบ',
  CHARACTER_LEVEL_INVALID: 'character level ผิด',
  CAPACITY_EXCEEDED: 'ความจุเกิน', RANK_NOT_UNLOCKED: 'ขั้นยังไม่เปิด',
  UNKNOWN_WEAPON: 'ไม่รู้จักอาวุธ',
  UNKNOWN_SLOT: 'ไม่มีช่องนี้', UNKNOWN_ITEM: 'ไม่รู้จักไอเทม', UNKNOWN_ROW: 'ไม่มีแถวนี้แล้ว',
  WRONG_SLOT: 'ใส่ผิดช่อง', DAMAGED_ITEM: 'ข้อมูลชิ้นเสีย', REQUIREMENT_NOT_MET: 'stat ที่ลงเองไม่ถึง',
  TWO_HANDED: 'อาวุธสองมือกินช่องนี้', DUPLICATE_ITEM: 'ใส่ชิ้นเดียวกันซ้ำ',
};
const CONDITIONS = [
  ['selfHpBelowBp', 'HP ตัวเองต่ำกว่า %', 'percent'], ['allyHpBelowBp', 'HP เพื่อนต่ำกว่า %', 'percent'],
  ['targetHpBelowBp', 'HP เป้าต่ำกว่า %', 'percent'],
  ['minTargets', 'โดนอย่างน้อย (เป้า)', 'number'], ['targetHasStatus', 'เป้าติดสถานะ', 'status'],
  ['targetLacksStatus', 'เป้าไม่ติดสถานะ', 'status'], ['enemyCastingBig', 'ศัตรูกำลังร่ายท่าใหญ่', 'check'],
  ['bossOnly', 'ใช้กับบอสเท่านั้น', 'check'],
  ['adjacentEnemiesAtLeast', 'ศัตรูติดตัวอย่างน้อย (ตัว)', 'number'], ['inDangerArea', 'ยืนในพื้นที่อันตราย', 'check'],
];

var data;
let build = FIRST();
let report;
let tab = '';
let detail = null;
let placing = 'hero';
let dragged = null;
let asked = 0;
let valuesOpen = false;

const skill = (id) => data.skills.find((s) => s.id === id);
// The server gives the name a skill goes by with the weapon held.
const nameOf = (id) => info(id)?.name ?? skill(id)?.name ?? id;
const info = (id) => report.skills.find((s) => s.id === id);
const errorsOf = (id) => report.errors.filter((e) => e.skillId === id);
const points = (id, from) => build.spentPoints
  .filter((p) => p.skill === id && (!from || p.from === from)).reduce((n, p) => n + p.points, 0);

function el(tag, props = {}, ...children) {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children.filter((c) => c !== null && c !== undefined && c !== false));
  return node;
}
const button = (label, click, props = {}) => el('button', { type: 'button', textContent: label, onclick: click, ...props });
const icon = (name) => el('span', { className: 'icon', textContent: name, ariaHidden: 'true' });
const span = (className, textContent) => el('span', { className, textContent });
const heading = (title, ...side) => el('div', { className: 'heading' }, el('h2', { textContent: title }), ...side);
const field = (label, input) => el('label', { className: 'field' }, span('', label), input);
// Gauge uses are shown by their English names.
const useName = (id) => id.replace(/([A-Z])/g, ' $1').replace(/^./, (c) => c.toUpperCase());
const option = (value, label, selected) => new Option(label, value, selected, selected);
function select(values, current, change, label = (v) => v) {
  const node = el('select', { onchange: () => change(node.value) });
  node.append(...values.map((v) => option(v, label(v), v === current)));
  return node;
}

async function json(url, options) {
  const response = await fetch(url, options);
  const body = await response.json();
  if (!response.ok) throw new Error(body.error ?? response.statusText);
  return body;
}

const ask = (candidate) => json('/api/editor/check', { method: 'POST', body: JSON.stringify(candidate) });

async function refresh() {
  const turn = ++asked;
  try {
    const answer = await ask(build);
    if (turn !== asked) return;
    report = answer;
    $('error').textContent = '';
    // A build saved by a newer game is left as it is.
    if (!newer) localStorage.setItem(STORE, JSON.stringify({ ...build, formatVersion: answer.json.formatVersion }));
    render();
  } catch (error) {
    $('error').textContent = error.message;
  }
}

function change(edit) {
  edit();
  return refresh();
}

// ---- points ----

async function add(id, from, count) {
  for (let i = 0; i < count; i++) {
    if (info(id)?.add.find((a) => a.from === from)?.blocked) break;
    const entry = build.spentPoints.find((p) => p.skill === id && p.from === from);
    if (entry) entry.points++;
    else build.spentPoints.push({ skill: id, from, points: 1 });
    await refresh();
  }
}

function remove(id, from) {
  const entry = build.spentPoints.find((p) => p.skill === id && p.from === from);
  if (!entry) return;
  return change(() => {
    entry.points--;
    build.spentPoints = build.spentPoints.filter((p) => p.points > 0);
  });
}

// Clearing a skill is only ever done on request: nothing that depends on a class is dropped by itself.
function forget(id) {
  return change(() => {
    build.spentPoints = build.spentPoints.filter((p) => p.skill !== id);
    build.loadout = build.loadout.filter((s) => s !== id);
    delete build.ranks[id];
    build.magicalSecrets = (build.magicalSecrets ?? []).filter((s) => s !== id);
    delete build.awakeChoices[id];
    delete build.conditions[id];
  });
}

// ---- panels ----

function renderProblems() {
  // A piece that cannot be worn is shown beside the build's own errors: it does nothing until put right.
  const all = [
    ...report.errors,
    ...report.equipment.problems.map((p) => ({ code: p.code, message: `ช่อง ${positionName(p.key)}: ${p.message}` })),
  ];
  const count = all.length;
  swap($('problems'), ...all.map((e, i) => el('div', { className: 'problem' },
    icon('error'),
    el('p', {},
      el('b', { textContent: i ? `${i + 1}.` : `พบ ${count} ปัญหา:` }),
      ` ${e.skillId ? `สกิล ${nameOf(e.skillId)} · ` : ''}${CODES[e.code] ?? e.code} `,
      span('muted', e.message)),
    e.skillId && button('ดูจุดที่มีปัญหา', () => show(e.skillId)),
    e.skillId && button('ลบสกิลนี้', () => forget(e.skillId), { className: 'solid-danger' }))));
}

// Levels of one class in a row are shown as one line until the player asks to edit them.
const openRuns = new Set();

function classRows() {
  const history = build.classHistory;
  const at = (i) => String(i + 1).padStart(2, '0');
  const single = (i) => el('div', { className: 'run' },
    span('index', at(i)),
    select(data.classes, history[i], (v) => change(() => { history[i] = v; })),
    button('✕', () => change(() => history.splice(i, 1)), { className: 'square', title: 'ลบ class level นี้' }));
  const rows = [];
  for (let i = 0, end; i < history.length; i = end) {
    for (end = i + 1; end < history.length && history[end] === history[i]; end++);
    const start = i;
    if (end - i === 1 || openRuns.has(i)) {
      for (let j = i; j < end; j++) rows.push(single(j));
    } else {
      rows.push(el('div', { className: 'run' },
        span('index wide', `${at(i)}–${at(end - 1)}`),
        span('name', `${history[i]} ×${end - i}`),
        button('แก้', () => { openRuns.add(start); renderClasses(); }, { className: 'mini' })));
    }
  }
  return rows;
}

function renderClasses() {
  const next = select(data.classes, tab, () => {});
  const job = el('input', {
    type: 'number', min: 1, max: data.maxJobLevel, value: build.currentJobLevel,
    onchange: () => change(() => { build.currentJobLevel = Number(job.value); }),
  });
  swap($('classes'), 
    heading(`ลำดับคลาส (${build.classHistory.length}/${data.maxClassLevel})`, span('tag', `JOB LV ${build.currentJobLevel}`)),
    el('div', { className: 'runs' }, ...classRows(),
      el('div', { className: 'run' }, next, button('+ class level', () => {
        tab = next.value;
        change(() => build.classHistory.push(next.value));
      }, { id: 'addClass', disabled: build.classHistory.length >= data.maxClassLevel }))),
    field('job level ของ class level สุดท้าย', job),
    ...report.classes.map((c) => el('div', { className: 'summary' },
      span('', `${c.id} Lv ${c.level} · ขั้น ${['-', 'I', 'II', 'III', 'IV', 'V'][c.tier]}`),
      span(c.spent > c.points ? 'over' : c.spent === c.points ? 'full' : '', `${c.spent}/${c.points} แต้ม`))));
}

// The values a fight starts from: label, field of the unit, and how to write it.
const percent = (bp) => `${bp / 100}%`;
const UNIT_VALUES = [
  ['HP', 'maxHp'], ['P.atk', 'pAtk'], ['M.atk', 'mAtk'],
  ['ตีทุก', 'attackIntervalMs', (v) => `${v / 1000} วิ`], ['โดน', 'accuracyBp', percent],
  ['หลบ', 'evasionBp', (v) => (v > data.evasionCapBp ? `${percent(v)} (ใช้ได้ ${percent(data.evasionCapBp)})` : percent(v))],
  ['คริ', 'critChanceBp', percent], ['ดาเมจคริ', 'critDamageBp', percent], ['armor', 'armor'],
  ['magicResist', 'magicResist'], ['ติดสถานะ', 'statusPowerBp', percent], ['ต้านสถานะ', 'statusResistBp', percent],
  ['ความเร็ว cooldown', 'cooldownSpeedBp', percent], ['ดาเมจต่ำสุด +', 'varianceMinBonusBp', percent],
  ['โอกาสดรอป +', 'dropChanceBp', percent],
];

// A value that tells where it comes from. The server says what it is made of; nothing is added up here.
function sourced(key, label, write) {
  const source = report.values.find((v) => v.key === key);
  const node = el('button', { type: 'button', className: 'sourced', textContent: write(source.value) });
  node.dataset.key = `value-${key}`;
  node.ariaLabel = `${label} ${node.textContent} มาจากไหน`;
  return explain(node, () => [
    el('h4', { textContent: `${label} มาจากไหน` }),
    el('table', {}, el('tbody', {},
      ...source.parts.map((part) => el('tr', {}, el('td', { textContent: part.label }),
        el('td', { className: 'num', textContent: write(part.amount) }))),
      el('tr', {}, el('td', { textContent: 'รวม' }), el('td', { className: 'num', textContent: write(source.value) })))),
    ...(source.fight.length ? [
      el('p', { textContent: 'เพิ่มระหว่างสู้ (ไม่รวมในตัวเลขข้างบน)' }),
      el('ul', {}, ...source.fight.map((line) => el('li', { textContent: line }))),
    ] : []),
  ]);
}

function setStat(id, value) {
  return change(() => { build.stats = { ...(build.stats ?? {}), [id]: Math.max(0, value) }; });
}

async function addStat(id, count) {
  for (let i = 0; i < count; i++) {
    const line = report.stats.lines.find((l) => l.id.toLowerCase() === id);
    if (line.blocked) break;
    await setStat(id, line.value + 1);
  }
}

// ---- clearing, with one step back ----

// The build as it was before the last clearing, offered until anything else is changed.
let undo = null;

function renderUndo() {
  if (undo && JSON.stringify(build) !== undo.after) undo = null;
  $('undo').hidden = !undo;
  if (undo) $('undoSaid').textContent = undo.said;
}

async function cleared(before, said = 'ล้างแล้ว') {
  await refresh();
  undo = { before, said, after: JSON.stringify(build) };
  renderUndo();
}

function clearStats() {
  const before = structuredClone(build);
  delete build.stats;
  return cleared(before);
}

// Points back to every class, and with them what only they paid for. Items and what they teach stay.
async function clearSkills() {
  const before = structuredClone(build);
  build.spentPoints = [];
  build.ranks = {};
  build.awakeChoices = {};
  delete build.magicalSecrets;
  try {
    const answer = await ask(build);
    const known = new Set(answer.skills.filter((s) => s.level > 0 || s.bonus > 0).map((s) => s.id));
    build.loadout = build.loadout.filter((id) => known.has(id));
  } catch (error) {
    build = before;
    $('error').textContent = error.message;
    return;
  }
  await cleared(before);
}

function renderStats() {
  const s = report.stats;
  const level = el('input', {
    type: 'number', id: 'characterLevel', min: 1, max: data.maxCharacterLevel, value: s.characterLevel,
    onchange: () => change(() => { build.characterLevel = Number(level.value); }),
  });
  const rows = [
    heading('Stat', span(`tag${s.spent > s.budget ? ' over' : ''}`, `เหลือ ${s.budget - s.spent}/${s.budget} แต้ม`),
      button('ล้าง stat', clearStats, { className: 'mini', disabled: !s.spent })),
    field(`character level (1–${data.maxCharacterLevel})`, level),
    ...s.lines.map((line, i) => {
      const stat = data.stats[i];
      return el('div', { className: 'stat', title: stat.text },
        span('stat-name', stat.name),
        button('−1', () => setStat(stat.id, line.value - 1), { disabled: line.value <= 0 }),
        span('stat-value', String(line.value)),
        button('+1', () => addStat(stat.id, 1), { disabled: !!line.blocked, title: line.blocked ?? `เพิ่ม 1 · ${stat.text}` }),
        button('+5', () => addStat(stat.id, 5), { disabled: !!line.blocked, title: line.blocked ?? 'เพิ่มสูงสุด 5' }),
        span('stat-cost', line.nextCost === null ? 'ตัน' : `${line.nextCost} แต้ม`));
    }),
  ];
  if (s.plain) {
    rows.push(el('details', { className: 'values', open: valuesOpen },
      el('summary', { textContent: 'ค่าจริง: คลาสอย่างเดียว → รวม stat และของที่ใส่' }),
      ...UNIT_VALUES.map(([label, key, write = String]) => el('div', { className: s.plain[key] === s.final[key] ? 'value' : 'value changed' },
        span('', label), span('', write(s.plain[key])), span('', '→'), sourced(key, label, write))),
      el('p', { className: 'muted', textContent: 'ยังไม่รวม passive และบัฟระหว่างสู้' })));
    rows.at(-1).addEventListener('toggle', (e) => { valuesOpen = e.target.open; });
  }
  swap($('stats'), ...rows);
}

function renderOptions() {
  const rows = [heading('นิสัยและสายย่อย')];
  // A weapon named without an item comes from an older build. It stays until the player takes it off.
  const weapon = data.weapons.find((w) => w.id === build.weapon);
  if (build.weapon) {
    const main = mainHand();
    rows.push(el('div', { className: 'entry old-weapon' },
      el('p', { textContent: `build นี้ใช้${weapon?.name ?? build.weapon}แบบเก่าที่ไม่มีไอเทม` }),
      weapon ? el('p', { className: 'muted', textContent: weapon.text }) : null,
      button('เอาออก', () => change(() => delete build.weapon), { className: 'mini' }),
      main ? button('ไปช่องอาวุธ', () => goToSlot(main.key), { className: 'mini' }) : null));
  }
  rows.push(field('นิสัยการเดิน', select(['', ...data.behaviors], build.behavior ?? '',
    (v) => change(() => { if (v) build.behavior = v; else delete build.behavior; }), (v) => v || (weapon ? 'ตามอาวุธ' : 'ตามคลาสแรก'))));
  if (report.needsElement || build.element) {
    rows.push(field('ธาตุประจำตัว', select(['', ...data.elements], build.element ?? '',
      (v) => change(() => { if (v) build.element = v; else delete build.element; }), (v) => v || 'ยังไม่เลือก')));
  }
  // A class taken off the build keeps its picks, so they must still be shown to be undone.
  const gone = Object.keys(build.subclasses)
    .filter((id) => !report.classes.some((c) => c.id === id))
    .map((id) => ({ id, subclassSlots: 0, subclasses: [] }));
  for (const c of [...report.classes, ...gone]) {
    const picked = build.subclasses[c.id] ?? [];
    if (!c.subclassSlots && !picked.length) continue;
    rows.push(el('div', { className: 'muted', textContent: `สายย่อย ${c.id}: เลือกได้ ${c.subclassSlots}` }));
    rows.push(el('div', { className: 'pair' }, ...[...new Set([...c.subclasses, ...picked])].map((id) => button(useName(id),
      () => change(() => {
        build.subclasses[c.id] = picked.includes(id) ? picked.filter((x) => x !== id) : [...picked, id];
      }), { className: picked.includes(id) ? 'on' : '' }))));
    const about = termsFor([...new Set([...c.subclasses, ...picked])].map((id) => `use:${id}`));
    if (about.length) rows.push(el('p', { className: 'muted terms' }, 'อ่าน: ', ...about));
  }
  swap($('options'), ...rows);
}

function renderCompanion() {
  const chosen = build.companion;
  const type = data.companions.find((t) => t.id === chosen?.type);
  const rows = [heading('คู่หู (Companion)'), select(['', ...data.companions.map((t) => t.id)], chosen?.type ?? '',
    (v) => change(() => { if (v) build.companion = { type: v, skills: [] }; else delete build.companion; }),
    (v) => (v ? useName(v) : 'ไม่พาคู่หู'))];
  const about = looks.companions[chosen?.type]?.about;
  if (about) rows.push(el('p', { className: 'muted', textContent: about }));
  // The server works the share out; the page only writes it.
  const share = report.companion;
  if (share) {
    rows.push(el('p', {
      className: 'muted',
      textContent: `พลังโจมตี ${share.atkBp / 100}% ของเจ้าของ${share.grows ? ` ที่เลเวล ${report.stats.characterLevel} (โตตามเลเวลตัวละคร)` : ''}`,
    }));
  }
  (type?.skills ?? []).forEach((k, i) => {
    const on = chosen.skills.includes(k.id);
    rows.push(el('button', {
      type: 'button', className: `pick${on ? ' chosen' : ''}`, ariaPressed: String(on),
      onclick: () => change(() => {
        chosen.skills = on ? chosen.skills.filter((x) => x !== k.id) : [...chosen.skills, k.id];
      }),
    }, el('span', { className: 'top' }, el('b', { textContent: `${i + 1}. ${k.name}` }), span('state', on ? 'เลือกแล้ว' : '')),
    span('muted', k.text)));
    const words = linked(k.text).filter((n) => typeof n !== 'string');
    if (words.length) rows.push(el('p', { className: 'muted terms' }, 'อ่าน: ', ...words));
  });
  swap($('companion'), ...rows);
}

function renderPlace() {
  const at = (cell, col, row) => cell && cell.col === col && cell.row === row;
  const lines = [];
  for (let row = data.board.playerRows - 1; row >= 0; row--) {
    lines.push(el('div', { className: `line${row % 2 ? ' odd' : ''}` }, ...Array.from({ length: data.board.cols }, (_, col) => {
      const hero = at(build.startCell, col, row);
      const pet = at(build.companion?.startCell, col, row);
      return button(hero ? 'ฉัน' : pet ? 'คู่' : '', () => change(() => {
        if (placing === 'pet' && build.companion) build.companion.startCell = { col, row };
        else build.startCell = { col, row };
      }), { className: hero ? 'hero' : pet ? 'pet' : '', title: `${col},${row}`, ariaLabel: `ช่อง ${col},${row}` });
    })));
  }
  const toggle = (label, who) => button(label, () => { placing = who; renderPlace(); },
    { className: placing === who ? 'on' : '' });
  swap($('place'), 
    heading(`ช่องเริ่ม (${data.board.cols}×${data.board.playerRows})`,
      el('div', { className: 'segmented' }, toggle('ฉัน', 'hero'), build.companion && toggle('คู่หู', 'pet'))),
    el('p', { className: 'muted', textContent: 'แถวบนคือแนวหน้า (น้ำเงิน = ฉัน, เขียว = คู่หู)' }),
    el('div', { className: 'board' }, ...lines),
    build.companion?.startCell ? button('คู่หูอัตโนมัติ', () => change(() => delete build.companion.startCell), { className: 'mini' }) : '');
}

// ---- tree ----

// The server's sentence starts with who it hits and what it costs; a card shows what comes after that.
function brief(entry) {
  const parts = (entry.now ?? entry.next ?? '').split(' · ');
  const cost = parts.findIndex((p) => p.startsWith('cooldown'));
  return parts.slice(cost + 1).join(' · ');
}

// Why a locked card is locked, in the words of the skill's own unlock data.
const tierOf = (classId, tier) => report.classes.find((c) => c.id === classId)?.tiers.find((t) => t.tier === tier);

function lockReason(s, tree, option) {
  if (option.code === 'NOT_UNLOCKED') return `ต้องอัป ${tree.classId} ถึง Lv ${tree.unlock}`;
  if (option.code === 'PREREQ_NOT_MET') {
    return `ต้องมี ${tree.requires.map((r) => (r.skill ? `${nameOf(r.skill)} Lv ${r.level}`
      : `สกิลคลาส level ${r.anyOfUnlock} สักตัว Lv ${r.level}`)).join(' และ ')}`;
  }
  if (option.code === 'LOWER_TIER_POINTS') {
    const paid = tierOf(tree.classId, tree.unlock ?? 0);
    return paid ? `ต้องใช้แต้ม ${tree.classId} ใน tier ต่ำกว่าอีก ${paid.needed - paid.below}` : CODES[option.code];
  }
  return CODES[option.code] ?? option.blocked;
}

function card(entry, treeClass, unlock) {
  const s = skill(entry.id);
  const tree = s.trees.find((t) => t.classId === treeClass) ?? { classId: treeClass, unlock, requires: [] };
  const errors = errorsOf(entry.id);
  const option = entry.add.find((a) => a.from === treeClass);
  const mine = points(entry.id, treeClass);
  const others = points(entry.id) - mine;
  const blocked = option?.blocked;
  // Points that higher tiers rest on stay until theirs are out.
  const held = mine ? option?.heldBy ?? [] : [];
  const holding = held.length ? `ลดไม่ได้: ต้องเอาแต้มของ ${held.map(nameOf).join(', ')} ออกก่อน` : null;
  // Sitting at the cap is normal, not something to warn about.
  const full = entry.level > 0 && entry.level >= entry.cap;
  const locked = !!blocked && !entry.level && !errors.length;
  const viewing = detail === entry.id;
  const badge = errors.length ? 'มีปัญหา' : viewing ? 'กำลังดู'
    : full ? 'เต็ม' : entry.level ? 'เรียนแล้ว' : locked ? 'ล็อก' : `0/${entry.cap}`;
  const line = errors.length ? span('line warn', errors.map((e) => CODES[e.code] ?? e.code).join(', '))
    : locked ? span('line', lockReason(s, tree, option)) : span('line', brief(entry));
  line.title = brief(entry);
  const foot = locked ? el('footer', {}, span('lv', `0/${entry.cap}`)) : el('footer', {},
    button('−1', () => remove(entry.id, treeClass), { disabled: !mine || held.length > 0, title: holding ?? (mine ? 'ลด' : 'ไม่มีแต้มจากคลาสนี้') }),
    span('lv', `Lv ${entry.level}${entry.bonus ? `+${entry.bonus}` : ''}/${entry.cap}`),
    el('span', { className: 'more' },
      button('+1', () => add(entry.id, treeClass, 1), { disabled: !option || !!blocked, title: blocked ?? 'เพิ่ม 1' }),
      button('+5', () => add(entry.id, treeClass, 5), { disabled: !option || !!blocked, title: blocked ?? 'เพิ่มสูงสุด 5' })));
  const cost = entry.capacity.ranks[entry.capacity.chosen] ?? entry.capacity.ranks[0];
  const room = s.passive && !cost.cost ? null : el('div', { className: 'room muted' },
    `ความจุ ${cost.cost}${entry.capacity.discountBp ? ` (ลด ${entry.capacity.discountBp / 100}%)` : ''}`,
    entry.level && cost.level < entry.level ? ` · ใช้ Lv ${cost.level}` : '');
  const node = el('article', {
    className: `card${entry.level ? ' learned' : ''}${locked ? ' locked' : ''}${errors.length ? ' bad' : ''}${viewing ? ' viewing reticle' : ''}`,
    onclick: (e) => { if (!e.target.closest('button')) show(entry.id); },
  },
  el('header', {},
    el('button', { type: 'button', className: 'name', textContent: nameOf(entry.id) + (s.passive ? ' (Passive)' : ''), onclick: () => show(entry.id) }),
    s.passive ? null : previewButton('skill', entry.id, nameOf(entry.id), () => report.weapon),
    span('badge', badge)),
  line,
  s.tags.length || s.withWeapon ? el('div', { className: 'tags' },
    s.withWeapon ? el('span', { className: 'tag weapon', title: 'ได้คุณสมบัติของอาวุธที่ถือ', textContent: 'อาวุธ' }) : null,
    ...s.tags.filter((t) => t.name !== 'ตีด้วยอาวุธ')
      .map((t) => el('span', { className: 'tag', title: t.axisName, textContent: t.name }))) : null,
  s.byWeapon[report.weapon] ? el('div', { className: 'muted weapon-effect', textContent: s.byWeapon[report.weapon] }) : null,
  room,
  others ? el('div', { className: 'muted', textContent: `${others} แต้มมาจากคลาสอื่น` }) : null,
  holding ? el('div', { className: 'muted', textContent: holding }) : null,
  foot);
  node.dataset.id = entry.id;
  node.dataset.unlock = unlock;
  return node;
}

// ---- items ----

const ITEMS = 'items';
const UNIT_SHOWN = [
  ['HP', 'maxHp'], ['P.atk', 'pAtk'], ['M.atk', 'mAtk'], ['ตีทุก (ms)', 'attackIntervalMs'],
  ['เดินช่องละ (ms)', 'moveMsPerHex'], ['ระยะตี', 'attackRange'], ['หลบ', 'evasionBp', true],
  ['คริ', 'critChanceBp', true], ['armor', 'armor'], ['magicResist', 'magicResist'],
];
let rollSeed = 1;
// The formula panel lives on while the items tab is drawn again around it.
let formula;
let formulaSlot = null;
// For each slot, a piece kept to compare what is worn now with; none compares with an empty slot.
const kept = {};

/** The build without the piece in the chosen slot, and then with it: what that piece is worth. */
function formulaView() {
  if (!formula) {
    const root = el('div');
    formula = { panel: formulaPanel(root), root, pick: el('select', { ariaLabel: 'ช่องที่เทียบ' }) };
    formula.pick.addEventListener('change', () => { formulaSlot = formula.pick.value; showFormula(); });
    formula.node = el('div', { className: 'compare-slot' },
      el('label', {}, span('', 'ช่องที่เทียบ '), formula.pick), formula.against = el('p', { className: 'muted' }), root);
    follow(formula.node);
  }
  showFormula();
  return formula.node;
}

function showFormula() {
  const worn = data.equipment.positions.filter((p) => build.equipment?.[p.key]);
  if (!worn.some((p) => p.key === formulaSlot)) formulaSlot = worn[0]?.key ?? '';
  formula.pick.replaceChildren(...(worn.length
    ? worn.map((p) => option(p.key, `${p.name}: ${itemOf(build.equipment[p.key].item)?.name ?? build.equipment[p.key].item}`, p.key === formulaSlot))
    : [option('', 'ยังไม่ได้ใส่อะไร', true)]));
  const equipment = { ...(build.equipment ?? {}) };
  const piece = equipment[formulaSlot];
  const old = kept[formulaSlot];
  if (old) equipment[formulaSlot] = old;
  else delete equipment[formulaSlot];
  formula.against.replaceChildren(old
    ? el('span', {}, `เทียบ: ${itemOf(old.item)?.name ?? old.item} ที่เก็บไว้ → ชิ้นที่ใส่อยู่ `,
      button('เทียบกับช่องว่างแทน', () => { delete kept[formulaSlot]; showFormula(); }, { className: 'mini' }))
    : 'เทียบ: ช่องว่าง → ชิ้นที่ใส่อยู่');
  formula.panel.show(piece
    ? { build: { ...build, equipment }, position: formulaSlot, piece }
    : { build });
}

const positionName = (key) => data.equipment.positions.find((p) => p.key === key)?.name ?? key;
const itemOf = (id) => data.equipment.items.find((i) => i.id === id);

function wear(key, piece) {
  formulaSlot = key;
  return change(() => {
    const worn = { ...(build.equipment ?? {}) };
    if (piece) worn[key] = piece;
    else delete worn[key];
    if (Object.keys(worn).length) build.equipment = worn;
    else delete build.equipment;
  });
}

async function roll(key, itemId, tier) {
  rollSeed += 1;
  const seed = Date.now() % 1000000000 + rollSeed;
  try {
    // Asked before the piece is put on, so its card is never drawn short of its value lines.
    await loadChoices(itemId);
    await wear(key, await json(`/api/editor/roll?item=${encodeURIComponent(itemId)}&seed=${seed}${tier ? `&tier=${tier}` : ''}`));
  } catch (error) {
    $('error').textContent = error.message;
  }
}

// The values each item can have, asked once.
const choices = new Map();
const asking = new Map();
function loadChoices(id) {
  if (!asking.has(id)) {
    asking.set(id, json(`/api/items/values?item=${encodeURIComponent(id)}`)
      .then((all) => { choices.set(id, all); })
      .catch((error) => { asking.delete(id); throw error; }));
  }
  return asking.get(id);
}
function choicesOf(id) {
  if (!choices.has(id)) loadChoices(id).then(render).catch((error) => { $('error').textContent = error.message; });
  return choices.get(id) ?? null;
}

// The listed value a roll position gives: the last one that starts at or below it.
const at = (values, position) => values.reduce((found, v, i) => (v.position <= position ? i : found), 0);
const nearest = (values, number) => values.reduce((best, v, i) => (Math.abs(v.number - number) < Math.abs(values[best].number - number) ? i : best), 0);

/** A value of a line, typed or slid. Only values the piece can roll; what is stored is their position. */
function valueInput(values, position, label, apply) {
  const index = at(values, position);
  const set = (i) => change(() => apply(values[i].position));
  const slide = el('input', { type: 'range', min: 0, max: values.length - 1, value: index, ariaLabel: `เลื่อนค่า ${label}`, disabled: values.length < 2 });
  slide.addEventListener('change', () => set(Number(slide.value)));
  const typed = el('input', {
    type: 'number', step: 'any', value: values[index].number, ariaLabel: `ค่าของ ${label}`,
    min: Math.min(values[0].number, values.at(-1).number), max: Math.max(values[0].number, values.at(-1).number),
  });
  typed.addEventListener('change', () => set(nearest(values, Number(typed.value))));
  return el('span', { className: 'value-input' }, slide, typed);
}

function everyValue(key, all, pick) {
  return change(() => {
    const piece = build.equipment[key];
    piece.base = all.base.map(pick);
    piece.rows = piece.rows.map((r) => ({ row: r.row, position: pick(all.rows.find((x) => x.id === r.row).values) }));
  });
}

// Rows are added at their lowest and taken from the end, so the number of rows is always the tier.
function setTier(key, all, tier) {
  return change(() => {
    const piece = build.equipment[key];
    piece.tier = tier;
    piece.rows = piece.rows.slice(0, tier);
    for (const row of all.rows) {
      if (piece.rows.length >= tier) break;
      if (!piece.rows.some((r) => r.row === row.id)) piece.rows.push({ row: row.id, position: 0 });
    }
  });
}

function valueLines(position, worn, all) {
  const key = position.key;
  const lines = [];
  all.base.forEach((values, i) => lines.push(el('div', { className: 'effect base' },
    span('', values[at(values, worn.base[i])].text),
    valueInput(values, worn.base[i], values[0].text, (p) => { build.equipment[key].base[i] = p; }))));
  worn.rows.forEach((roll, i) => {
    const row = all.rows.find((r) => r.id === roll.row);
    if (!row) return;
    const text = row.values[at(row.values, roll.position)].text;
    let name = span('', text);
    if (all.rolled) {
      const taken = worn.rows.map((r) => r.row);
      name = select(all.rows.map((r) => r.id).filter((id) => id === row.id || !taken.includes(id)), row.id,
        (id) => change(() => { build.equipment[key].rows[i] = { row: id, position: roll.position }; }),
        (id) => (id === row.id ? text : all.rows.find((r) => r.id === id).range));
      name.ariaLabel = `แถวที่ ${i + 1}`;
    }
    lines.push(el('div', { className: `effect ${row.group}` }, name,
      valueInput(row.values, roll.position, text, (p) => { build.equipment[key].rows[i].position = p; })));
  });
  return lines;
}

const mainHand = () => data.equipment.positions.find((p) => p.holdsWeapon && !p.takesSecondWeapon);

// Opens the items tab at one slot.
function goToSlot(key) {
  tab = ITEMS;
  setPane('tree');
  const pick = $('rows').querySelector(`[data-key="${CSS.escape(key)}"] select`);
  pick?.scrollIntoView({ block: 'center' });
  pick?.focus({ preventScroll: true });
}

function pieceCard(position) {
  const worn = build.equipment?.[position.key];
  const main = position.takesSecondWeapon && mainHand();
  const held = main ? itemOf(build.equipment?.[main.key]?.item) : null;
  // The two-handed weapons a passive lets the other hand hold beside this one.
  const paired = (i) => i.twoHanded && i.id !== held?.id
    && report.pairs.some((p) => p.open && p.weapons.includes(i.weaponKind));
  // A two-handed weapon fills the second hand too, unless a pair of them may be held.
  if (position.takesSecondWeapon && !worn) {
    if (held?.twoHanded && report.pairs.length && !report.pairs.some((p) => p.open)) {
      const card = el('article', { className: 'piece held' },
        el('header', {}, span('eyebrow', position.name), span('tag', 'ยังไม่ปลด')),
        el('p', { textContent: 'ถือเล่มที่สองได้เมื่อปลด' }),
        ...report.pairs.map((p) => el('p', { className: 'muted', textContent: p.needs })));
      card.dataset.key = position.key;
      return card;
    }
    if (held?.twoHanded && !report.pairs.length) {
      const card = el('article', { className: 'piece held' },
        el('header', {}, span('eyebrow', position.name), span('tag', 'ถือสองมือ')),
        button(held.name, () => goToSlot(main.key), { className: 'held-name', title: `ไปที่ช่อง ${main.name}` }));
      card.dataset.key = position.key;
      return card;
    }
  }
  const shown = report.equipment.pieces.find((p) => p.key === position.key);
  const problem = report.equipment.problems.find((p) => p.key === position.key);
  const choices = data.equipment.items.filter((i) => position.slots.includes(i.slot)
    && (held?.twoHanded ? paired(i) : !(i.slot !== position.slot && i.twoHanded)));
  const item = worn && itemOf(worn.item);
  const pick = select(['', ...choices.map((i) => i.id), ...(worn && !item ? [worn.item] : [])], worn?.item ?? '',
    (v) => (v ? roll(position.key, v) : wear(position.key, null)),
    (v) => (v ? itemOf(v)?.name ?? v : 'ไม่ใส่'));
  pick.ariaLabel = `ไอเทมช่อง ${position.name}`;
  const card = el('article', { className: `piece${problem ? ' bad' : ''}${worn ? ' worn' : ''}` },
    el('header', {}, span('eyebrow', position.name), item && previewButton('item', item.id, item.name),
      item && span('tag', item.rolled ? `${item.kind} · ${worn.tier} แถว` : item.kind)),
    pick);
  card.dataset.key = position.key;
  card.append(el('a', { className: 'browse', href: `items.html?pick=${encodeURIComponent(position.key)}&${position.slots.map((s) => `slot=${encodeURIComponent(s)}`).join('&')}&wear=1`,
    textContent: 'ค้นในรายการไอเทม' }));
  if (!worn) return card;
  if (problem) card.append(el('p', { className: 'why', textContent: `${CODES[problem.code] ?? problem.code} (${problem.code})` }));
  if (item) {
    card.append(el('p', { className: 'muted' }, ...linked(item.description)));
    if (item.weapon) card.append(el('p', { className: 'muted', textContent: item.weapon }));
    if (item.weapon && position.holdsWeapon && !position.takesSecondWeapon) {
      const helped = (build.loadout ?? []).filter((id) => skill(id)?.byWeapon[report.weapon]).length;
      card.append(el('p', { className: 'muted weapon-count', textContent: `สกิลที่ใส่อยู่ ${helped} ตัวได้ผลจากอาวุธนี้` }));
    }
    if (item.requires.length) card.append(el('p', { className: 'muted', textContent: `ต้องลง ${item.requires.join(', ')}` }));
  }
  const all = item && choicesOf(item.id);
  if (all) card.append(...valueLines(position, worn, all));
  if (shown) shown.powers.forEach((text) => card.append(el('div', { className: 'effect power' }, el('span', {}, ...linked(text)))));
  if (item) {
    card.append(el('details', {}, el('summary', { textContent: `แถวที่ออกได้ (${item.possible.length})` }),
      ...item.possible.map((r) => el('p', { className: `muted ${r.group}` }, r.group === 'rare' ? '★ ' : '', ...linked(r.text)))));
    const actions = el('div', { className: 'actions' }, button('สุ่มใหม่', () => roll(position.key, item.id), { className: 'mini' }));
    if (all) {
      actions.append(
        button('สูงสุดทุกแถว', () => everyValue(position.key, all, (v) => v.at(-1).position), { className: 'mini' }),
        button('ต่ำสุดทุกแถว', () => everyValue(position.key, all, (v) => v[0].position), { className: 'mini' }));
    }
    if (item.rolled && all) {
      const tier = select(all.tiers.map(String), String(worn.tier), (v) => setTier(position.key, all, Number(v)), (v) => `${v} แถว`);
      tier.ariaLabel = `จำนวนแถวของ ${item.name}`;
      actions.append(tier);
    }
    actions.append(button('ใช้ชิ้นนี้เป็นตัวเทียบ', () => { kept[position.key] = structuredClone(worn); formulaSlot = position.key; showFormula(); }, { className: 'mini' }));
    card.append(actions);
  }
  return card;
}

function itemsView() {
  const { before, after, sets } = report.equipment;
  const rows = [];
  if (before && after) {
    rows.push(el('div', { className: 'sheet' }, el('h4', { textContent: 'ค่าตัวละคร: ไม่ใส่ → ใส่' }),
      ...UNIT_SHOWN.map(([label, key, share]) => {
        const write = (v) => (share ? percent(v) : String(v));
        return el('div', { className: before[key] === after[key] ? 'value' : 'value changed' },
          span('', label), span('', write(before[key])), span('', '→'), sourced(key, label, write));
      }),
      el('p', { className: 'muted', textContent: 'โบนัส % ผลติดตัว และชุด ทำงานระหว่างสู้ ไม่รวมในตารางนี้' })));
  }
  if (sets.length) {
    rows.push(el('div', { className: 'sheet' }, ...sets.flatMap((s) => [
      el('h4', { textContent: `ชุด${s.name} ${s.count}/${s.total} ชิ้น` }),
      ...s.bonuses.map((b) => el('p', { className: b.active ? 'on' : 'off', textContent: `${b.active ? '✓' : '·'} ${b.count} ชิ้น: ${b.text.join(', ')}` })),
    ])));
  }
  rows.push(formulaView());
  rows.push(el('div', { className: 'pieces' }, ...data.equipment.positions.map(pieceCard)));
  return rows;
}

function renderTree() {
  const classes = report.classes.map((c) => c.id);
  if (tab !== ITEMS && !classes.includes(tab)) tab = classes[0] ?? data.classes[0];
  const tabButton = (id, label) => button(label, () => { tab = id; renderTree(); }, { className: id === tab ? 'on' : '' });
  const worn = Object.keys(build.equipment ?? {}).length;
  $('clearPoints').disabled = !(build.spentPoints.length || Object.keys(build.ranks).length
    || Object.keys(build.awakeChoices).length || build.magicalSecrets?.length);
  swap($('tabs'), ...report.classes.map((c) => tabButton(c.id, `${c.id} (${c.level})`)),
    tabButton(ITEMS, `ไอเทม (${worn})`));
  // Room under the cards, so one that gets shorter does not pull the page down with it.
  $('rows').classList.toggle('items', tab === ITEMS);
  if (tab === ITEMS) {
    swap($('lines'));
    swap($('rows'), ...itemsView());
    return;
  }

  const own = data.skills.map((s) => ({ s, tree: s.trees.find((t) => t.classId === tab) })).filter((x) => x.tree && info(x.s.id));
  const unlocks = [...new Set(own.map((x) => x.tree.unlock))].sort((a, b) => a - b);
  const tier = (label, note, locked, cards) => el('div', { className: `tier${locked ? ' shut' : ''}` },
    el('div', { className: 'label' }, span('chip', label), span('muted', note)),
    el('div', { className: 'cards' }, ...cards));
  const rows = unlocks.map((u) => {
    const here = own.filter((x) => x.tree.unlock === u);
    const blockedBy = (code) => here.every((x) => info(x.s.id).add.find((a) => a.from === tab)?.code === code && !info(x.s.id).level);
    const closed = blockedBy('NOT_UNLOCKED');
    const paid = tierOf(tab, u);
    const progress = paid?.needed ? `ใช้ใน tier ต่ำกว่าแล้ว ${Math.min(paid.below, paid.needed)}/${paid.needed}` : '';
    const note = closed ? `ยังล็อก · ต้องมี ${tab} level ${u}` : progress || 'ปลดล็อกแล้ว';
    return tier(`${tab} level ${u}`, closed && progress ? `${note} · ${progress}` : note, closed || blockedBy('LOWER_TIER_POINTS'),
      here.map((x) => card(info(x.s.id), tab, u)));
  });
  const secrets = hasSecrets(tab) ? (build.magicalSecrets ?? []).map(info).filter(Boolean) : [];
  if (secrets.length) rows.push(tier('Magical Secrets', '', false, secrets.map((e) => card(e, tab, 0))));
  swap($('rows'), ...rows);
  drawLines(own);
}

// From each prerequisite down to the skill that needs it; dashed when any one of a level will do.
function drawLines(own) {
  const box = $('tree').getBoundingClientRect();
  const cards = new Map([...$('rows').querySelectorAll('.card')].map((c) => [c.dataset.id, c.getBoundingClientRect()]));
  const paths = [];
  for (const { s, tree } of own) {
    for (const r of tree.requires) {
      const from = r.skill ? [r.skill] : own.filter((x) => x.tree.unlock === r.anyOfUnlock).map((x) => x.s.id);
      for (const id of from) {
        const a = cards.get(id);
        const b = cards.get(s.id);
        if (!a || !b) continue;
        const x2 = b.left + b.width / 2 - box.left;
        const y2 = b.top - box.top;
        // A far-off prerequisite gets a short stub, so lines never run across other cards.
        const near = y2 - (a.bottom - box.top) < 90;
        const x1 = near ? a.left + a.width / 2 - box.left : x2;
        const y1 = near ? a.bottom - box.top : y2 - 14;
        const path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
        path.setAttribute('d', `M${x1},${y1} C${x1},${(y1 + y2) / 2} ${x2},${(y1 + y2) / 2} ${x2},${y2}`);
        path.setAttribute('class', `${r.skill ? '' : 'any'} ${points(id) >= r.level ? 'met' : ''}`);
        paths.push(path);
      }
    }
  }
  swap($('lines'), ...paths);
}

function show(id) {
  detail = id;
  const tree = skill(id)?.trees.find((t) => report.classes.some((c) => c.id === t.classId));
  if (tree && !skill(id).trees.some((t) => t.classId === tab)) tab = tree.classId;
  render();
}

const GROUPS = { melee: 'อาวุธประชิด', ranged: 'ธนู' };

// The aim seen from above: the dot is the one using it, facing right.
function aimPicture(cells) {
  if (!cells.length) return null;
  const all = [{ q: 0, r: 0 }, ...cells].map((c) => ({ x: (c.q + c.r / 2) * 14, y: c.r * 12 }));
  const xs = all.map((p) => p.x);
  const ys = all.map((p) => p.y);
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  const width = Math.max(...xs) - Math.min(...xs) + 16;
  const height = Math.max(...ys) - Math.min(...ys) + 16;
  svg.setAttribute('viewBox', `${Math.min(...xs) - 8} ${Math.min(...ys) - 8} ${width} ${height}`);
  svg.setAttribute('width', width);
  svg.setAttribute('height', height);
  svg.setAttribute('class', 'aim');
  svg.setAttribute('role', 'img');
  svg.setAttribute('aria-label', `โดน ${cells.length} ช่อง`);
  all.forEach((p, i) => {
    const dot = document.createElementNS('http://www.w3.org/2000/svg', 'circle');
    dot.setAttribute('cx', p.x);
    dot.setAttribute('cy', p.y);
    dot.setAttribute('r', i ? 6 : 4);
    dot.setAttribute('class', i ? 'hit' : 'self');
    svg.append(dot);
  });
  return svg;
}

function renderDetail() {
  const entry = detail && info(detail);
  const head = el('header', {}, el('div', {}, span('eyebrow', 'รายละเอียดสกิล'),
    el('h3', { textContent: entry ? nameOf(entry.id) : '—' })),
  entry ? span('tag', `Lv ${entry.level}/${entry.cap}${entry.bonus ? ` +${entry.bonus} จากไอเทม` : ''}`) : null);
  const rows = [head];
  if (!entry) {
    rows.push(el('p', { className: 'muted', textContent: 'กดการ์ดสกิลเพื่อดู' }));
  } else {
    // The server sends one sentence per level; its parts are shown line by line, changed ones marked.
    const now = entry.now?.split(' · ') ?? [];
    const box = (title, lines, name, known) => el('div', { className: name }, el('h4', { textContent: title }),
      ...lines.map((line) => el('p', { className: known && !known.includes(line) ? 'diff' : '' }, ...linked(line))));
    rows.push(el('div', { className: 'compare' },
      entry.now ? box(`ตอนนี้ (Lv ${entry.level})`, now, 'now') : null,
      entry.next ? box(`ถัดไป (Lv ${entry.level + 1})`, entry.next.split(' · '), 'next', entry.now ? now : null) : null));
    if (entry.forms.length) {
      rows.push(span('eyebrow plain', 'ท่าตามอาวุธ'));
      rows.push(el('div', { className: 'forms' }, ...entry.forms.map((f) => el('div', { className: f.held ? 'held' : '' },
        el('h4', { textContent: `${GROUPS[f.group] ?? f.group}: ${f.name}${f.held ? ' (ถืออยู่)' : ''}` }),
        aimPicture(f.cells),
        ...f.text.split(' · ').map((line) => el('p', {}, ...linked(line)))))));
    }
    if (!skill(entry.id).passive || entry.capacity.ranks[0].cost) {
      const off = entry.capacity.discountBp;
      rows.push(span('eyebrow plain', `ความจุต่อขั้น${off ? ` (ลดแล้ว ${off / 100}%)` : ''}`));
      rows.push(el('p', { className: 'muted', textContent: entry.capacity.ranks
        .map((r) => `ขั้น ${r.rank}: ${r.cost}${r.open ? '' : ' (ยังไม่เปิด)'}`).join(' · ') }));
    }
    if (entry.awakeChoices.length) {
      rows.push(span('eyebrow plain', `ทางเลือก AWAKE${entry.awakeOpen ? '' : ' (ยังไม่เปิด)'}`));
      rows.push(el('div', { className: 'awakes' }, ...entry.awakeChoices.map((text, i) => el('button', {
        type: 'button', className: build.awakeChoices[entry.id] === i ? 'chosen' : '',
        ariaPressed: String(build.awakeChoices[entry.id] === i),
        onclick: () => change(() => { build.awakeChoices[entry.id] = i; }),
      }, el('b', { textContent: `ทางที่ ${i + 1}: ${nameOf(entry.id)} II` }), span('', text)))));
      // A button cannot hold another, so the words of the choices are listed under them.
      const words = linked(entry.awakeChoices.join(' ')).filter((n) => typeof n !== 'string');
      if (words.length) rows.push(el('p', { className: 'muted terms' }, 'อ่าน: ', ...words));
    }
  }
  swap($('detail'), ...rows);
}

// ---- loadout, gauge, secrets ----
const hasSecrets = (id) => report?.classes.some((c) => c.id === id && c.secrets);

const conditionText = (id) => CONDITIONS.filter(([field]) => build.conditions[id]?.[field] !== undefined)
  .map(([field, label, kind]) => {
    const value = build.conditions[id][field];
    return kind === 'check' ? label : `${label} ${kind === 'percent' ? value / 100 : value}`;
  });
const openConditions = new Set();

// The count button opens the editor; chips under the row say what is set.
function conditionParts(id, redraw) {
  const current = build.conditions[id] ?? {};
  const set = (field, value) => change(() => {
    const next = { ...(build.conditions[id] ?? {}) };
    if (value === null) delete next[field];
    else next[field] = value;
    if (Object.keys(next).length) build.conditions[id] = next;
    else delete build.conditions[id];
  });
  const summary = conditionText(id);
  const toggle = button(`${summary.length}/${CONDITIONS.length}`, () => {
    if (!openConditions.delete(id)) openConditions.add(id);
    redraw();
  }, { className: 'count', title: 'เงื่อนไข', ariaExpanded: String(openConditions.has(id)) });
  const below = [];
  if (summary.length) {
    below.push(el('div', { className: 'chips' }, span('muted', `เงื่อนไข (${summary.length}/${CONDITIONS.length}):`),
      ...summary.map((t) => span('chip', t))));
  }
  if (openConditions.has(id)) {
    below.push(el('div', { className: 'conditions' }, ...CONDITIONS.map(([field, label, kind]) => {
      let input;
      if (kind === 'status') {
        input = select(['', ...data.statuses], current[field] ?? '', (v) => set(field, v || null), (v) => v || '-');
      } else if (kind === 'check') {
        input = el('input', { type: 'checkbox', checked: !!current[field], onchange: () => set(field, input.checked || null) });
      } else {
        const scale = kind === 'percent' ? 100 : 1;
        input = el('input', {
          type: 'number', min: 0, value: current[field] === undefined ? '' : current[field] / scale,
          onchange: () => set(field, input.value === '' ? null : Math.round(Number(input.value) * scale)),
        });
      }
      return el('label', {}, label, input);
    })));
  }
  return { toggle, below };
}

function move(list, from, to) {
  if (to < 0 || to >= list.length) return;
  change(() => list.splice(to, 0, ...list.splice(from, 1)));
}

// The rank buttons of an equipped skill; the server says which are open and what each costs.
function rankRow(id) {
  const { capacity } = info(id) ?? {};
  if (!capacity) return null;
  const chosen = capacity.ranks[capacity.chosen];
  return el('div', { className: 'ranks' }, span('muted', 'ขั้น'),
    ...capacity.ranks.map((r) => button(String(r.rank), () => change(() => { build.ranks[id] = r.rank; }), {
      className: r.rank === capacity.chosen ? 'on' : '',
      ariaPressed: String(r.rank === capacity.chosen),
      disabled: !r.open,
      title: r.open ? `Lv ${r.level} · ความจุ ${r.cost}` : 'ยังไม่เปิด',
    })),
    span('muted', chosen ? `ใช้ Lv ${chosen.level} · ความจุ ${chosen.cost}` : ''));
}

function ordered(list, key, label, problem, redraw, withConditions) {
  return list.map((id, i) => {
    const parts = withConditions ? conditionParts(id, redraw) : { toggle: null, below: [] };
    const node = el('div', { className: `entry${problem(id) ? ' bad' : ''}`, draggable: true },
      el('div', { className: 'top' },
        span('index', `${i + 1}.`), el('b', { textContent: label(id) }),
        parts.toggle,
        button('↑', () => move(list, i, i - 1), { className: 'square', disabled: i === 0, ariaLabel: 'เลื่อนขึ้น' }),
        button('↓', () => move(list, i, i + 1), { className: 'square', disabled: i === list.length - 1, ariaLabel: 'เลื่อนลง' }),
        button('✕', () => change(() => {
          list.splice(i, 1);
          if (key === 'loadout') delete build.ranks[id];
        }), { className: 'square', ariaLabel: 'นำออก' })),
      key === 'loadout' ? rankRow(id) : null,
      problem(id) ? el('div', { className: 'muted', textContent: `⚠ ${problem(id)}` }) : null,
      ...parts.below);
    node.dataset.key = `${key}:${id}`;
    node.addEventListener('dragstart', () => { dragged = { key, i }; });
    node.addEventListener('dragover', (e) => e.preventDefault());
    node.addEventListener('drop', (e) => {
      e.preventDefault();
      if (dragged?.key === key) move(list, dragged.i, i);
    });
    return node;
  });
}

function capacitySources({ base, fromLevel, fromInt, fromPassives, fromItems }) {
  return `พื้นฐาน ${base} + เลเวล ${fromLevel} + INT ${fromInt} + passive ${fromPassives}${fromItems ? ` + ไอเทม ${fromItems}` : ''}`;
}

function capacityBreakdown({ used, pool, sources }) {
  const parts = [['พื้นฐาน', sources.base], ['character level', sources.fromLevel], ['INT', sources.fromInt],
    ['passive', sources.fromPassives], ['ไอเทม', sources.fromItems]].filter(([, amount]) => amount);
  const row = (label, amount) => el('tr', {}, el('td', { textContent: label }), el('td', { className: 'num', textContent: String(amount) }));
  return [
    el('h4', { textContent: 'ความจุมาจากไหน' }),
    el('table', {}, el('tbody', {}, ...parts.map((p) => row(...p)), row('รวม', pool))),
    el('p', { textContent: `ใช้ไป ${used} จากสกิลที่ใส่และ passive ที่เรียน` }),
  ];
}

function renderLoadout() {
  const learned = report.skills.filter((s) => (s.level > 0 || s.bonus > 0) && !skill(s.id).passive && !build.loadout.includes(s.id));
  const { used, pool } = report.capacity;
  const room = el('button', { type: 'button', className: 'sourced', textContent: `ความจุ ${used}/${pool}` });
  room.dataset.key = 'value-capacity';
  explain(room, () => capacityBreakdown(report.capacity));
  swap($('loadout'), 
    heading(`สกิลที่ใส่ (${build.loadout.length}/${data.maxActive})`, span('muted', 'เรียงลำดับใช้ก่อน')),
    el('div', { className: `capacity${used > pool ? ' over' : ''}` },
      room,
      el('progress', { max: pool, value: Math.min(used, pool), ariaLabel: `ใช้ความจุ ${used} จาก ${pool}` })),
    el('p', { className: 'muted', textContent: capacitySources(report.capacity.sources) }),
    ...ordered(build.loadout, 'loadout', nameOf, (id) => errorsOf(id).map((e) => CODES[e.code] ?? e.code).join(', '),
      renderLoadout, true),
    ...learned.map((s) => button(`+ เพิ่ม ${nameOf(s.id)} เข้าคิว (ความจุ ${s.capacity.ranks[s.capacity.chosen].cost})`,
    () => change(() => build.loadout.push(s.id)),
    { className: 'dashed', disabled: build.loadout.length >= data.maxActive })));
}

// A null list means the game opens each class's base mechanic and the chosen subclasses.
function renderGauges() {
  const chosen = build.gaugeUses;
  const rows = [heading(`วิธีใช้ Gauge (สูงสุด ${data.maxGaugeUses})`, chosen
    ? button('อัตโนมัติ', () => change(() => delete build.gaugeUses), { className: 'mini' })
    : button('จัดเอง', () => change(() => { build.gaugeUses = []; }), { className: 'mini' }))];
  if (!chosen) {
    rows.push(el('div', { className: 'entry muted', textContent: 'อัตโนมัติ: สายย่อยที่เลือก แล้วกลไกพื้นฐาน' }));
  } else {
    const usable = (id) => (report.gaugeUses.some((u) => u.id === id) ? '' : 'ใช้ไม่ได้กับ build นี้');
    rows.push(...ordered(chosen, 'gauge', useName, usable, renderGauges, false),
      ...report.gaugeUses.filter((u) => !chosen.includes(u.id)).map((u) => button(`+ ${useName(u.id)}`,
        () => change(() => chosen.push(u.id)), { className: 'dashed', disabled: chosen.length >= data.maxGaugeUses })));
  }
  if (report.classes.some((c) => c.secrets)) {
    for (const [id, label] of [['songHeal', 'เพลงฮีล'], ['songCharm', 'เพลงสะกด']]) {
      const parts = conditionParts(id, renderGauges);
      rows.push(el('div', { className: 'entry' }, el('div', { className: 'top' }, el('b', { textContent: label }), parts.toggle),
        ...parts.below));
    }
  }
  const about = termsFor([...report.classes.flatMap((c) => c.mechanics.map((id) => `gauge:${id}`)),
    ...report.gaugeUses.map((u) => `use:${u.id}`)]);
  if (about.length) rows.push(el('p', { className: 'muted terms' }, 'อ่าน: ', ...about));
  swap($('gauges'), ...rows);
}

function renderSecrets() {
  const taken = build.magicalSecrets ?? [];
  if (!report.secretSlots && !taken.length) {
    swap($('secrets'));
    return;
  }
  const set = (list) => change(() => {
    if (list.length) build.magicalSecrets = list;
    else delete build.magicalSecrets;
  });
  const choices = report.secretOptions.filter((id) => !taken.includes(id));
  swap($('secrets'), 
    heading(`Magical Secrets (${taken.length}/${report.secretSlots})`),
    el('div', { className: 'row' }, ...taken.map((id) => button(`✕ ${nameOf(id)}`, () => set(taken.filter((x) => x !== id))))),
    ...(taken.length < report.secretSlots
      ? [select(['', ...choices], '', (v) => { if (v) { tab = report.classes.find((c) => c.secrets).id; set([...taken, v]); } }, (v) => (v ? nameOf(v) : 'เลือกสกิล'))]
      : []));
}

function render() {
  keepPlace(draw);
}

function draw() {
  renderUndo();
  if (document.activeElement !== $('name')) $('name').value = build.name;
  renderProblems();
  renderClasses();
  renderStats();
  renderOptions();
  renderCompanion();
  renderPlace();
  renderTree();
  renderDetail();
  renderLoadout();
  renderGauges();
  renderSecrets();
}

// The server writes the build the way the game reads it, so that is what is saved and loaded.
function adopt(canonical) {
  build = {
    spentPoints: [], awakeChoices: {}, subclasses: {}, loadout: [], ranks: {}, conditions: {}, ...canonical,
  };
  if (canonical.skills) delete build.skills;
}

function save() {
  const url = URL.createObjectURL(new Blob([JSON.stringify(report.json, null, 2)], { type: 'application/json' }));
  el('a', { href: url, download: `${(build.name || 'build').replace(/[\\/:*?"<>|]/g, '_')}.json` }).click();
  URL.revokeObjectURL(url);
}

async function load(text) {
  try {
    const answer = await ask(JSON.parse(text));
    if (answer.json.skills) throw new Error('ไฟล์นี้ระบุเลเวลสกิลโดยตรง (build สำหรับทดสอบ) หน้านี้ต้องใช้ spentPoints');
    adopt(answer.json);
    await refresh();
  } catch (error) {
    $('error').textContent = `โหลดไม่ได้: ${error.message}`;
  }
}

// A build from a link takes the place of the one in the browser, which is kept to go back to.
async function openShared(link) {
  const note = document.createElement('p');
  note.className = 'shared-note';
  document.querySelector('header').after(note);
  if (link.error || link.what.kind !== 'build') {
    note.textContent = link.error ?? 'ลิงก์นี้ไม่ใช่ build';
    return;
  }
  // Once only: a reload must not throw away what was changed since.
  history.replaceState(null, '', location.pathname);
  const before = localStorage.getItem(STORE);
  if (before) localStorage.setItem(`${STORE}-before-link`, before);
  adopt(link.what.build);
  localStorage.setItem(STORE, JSON.stringify(build));
  note.textContent = `${link.note} `;
  if (before) {
    const back = document.createElement('button');
    back.type = 'button';
    back.textContent = 'กลับไป build เดิมของฉัน';
    back.onclick = () => {
      localStorage.setItem(STORE, before);
      location.reload();
    };
    note.append(back);
  }
}

function fight() {
  sessionStorage.setItem('fight', JSON.stringify({
    custom: build, stage: Number($('stage').value), preset: $('preset').value, seed: Number($('seed').value),
  }));
  location.href = 'index.html#custom';
}

// Which part a narrow screen shows.
function setPane(pane) {
  document.body.dataset.pane = pane;
  for (const b of $('panes').children) b.classList.toggle('on', b.dataset.pane === pane);
  renderTree();
}

async function init() {
  const [all, presets] = await Promise.all([json('/api/editor/data'), json('/api/presets'), loadLooks()]);
  data = all;
  $('preset').replaceChildren(...presets.presets.map((p) => new Option(`${p.id} (${p.count} ตัว)`, p.id)));
  const showHint = () => { $('preset-hint').textContent = groupHint($('preset').value); };
  $('preset').addEventListener('change', showHint);
  const last = JSON.parse(sessionStorage.getItem('fight') ?? 'null');
  if (last) {
    $('stage').value = last.stage;
    $('preset').value = last.preset;
    $('seed').value = last.seed;
  }
  showHint();
  try {
    const stored = JSON.parse(localStorage.getItem(STORE));
    newer = (stored?.formatVersion ?? 1) > data.buildFormat;
    adopt(stored ?? FIRST());
    const answer = await ask(build);
    // An older build is taken over as the server brought it up to date.
    if (stored && (stored.formatVersion ?? 1) < data.buildFormat) adopt(answer.json);
  } catch {
    build = FIRST();
  }
  offer(() => ({ page: 'editor.html', kind: 'build', build }));
  const link = await shared();
  if (link) await openShared(link);
  // Coming back from the item list, or a link to it, opens the items tab.
  if (location.hash === '#items') tab = ITEMS;
  $('name').addEventListener('change', () => change(() => { build.name = $('name').value; }));
  $('save').addEventListener('click', save);
  buildCodes({
    current: () => build,
    // A build from a code takes the place of this one and can be undone, like a clearing.
    apply: async (canonical) => {
      const before = structuredClone(build);
      openRuns.clear();
      openConditions.clear();
      adopt(canonical);
      detail = null;
      await cleared(before, 'ใช้ build จากโค้ดแล้ว');
    },
  });
  $('clearPoints').addEventListener('click', clearSkills);
  $('undoButton').addEventListener('click', () => {
    build = undo.before;
    undo = null;
    refresh();
  });
  // Starting over throws the build away, so it is confirmed in a dialog.
  $('reset').addEventListener('click', () => {
    $('confirmText').textContent = `การเริ่มใหม่จะล้างลำดับคลาส stat สกิลที่อัป และเงื่อนไขทั้งหมดของ build "${build.name}"`;
    $('confirm').showModal();
  });
  $('confirm').addEventListener('close', () => {
    if ($('confirm').returnValue !== 'yes') return;
    openRuns.clear();
    openConditions.clear();
    change(() => { build = FIRST(); detail = null; });
  });
  $('panes').addEventListener('click', (e) => {
    const pane = e.target.closest('button')?.dataset.pane;
    if (pane) setPane(pane);
  });
  $('load').addEventListener('change', async () => {
    const file = $('load').files[0];
    if (file) await load(await file.text());
    $('load').value = '';
  });
  $('go').addEventListener('click', fight);
  window.addEventListener('resize', () => report && renderTree());
  await refresh();
  if (newer) {
    $('error').textContent = 'build ที่เก็บในเบราว์เซอร์นี้มาจากเกมรุ่นใหม่กว่า จึงยังเก็บไว้ตามเดิม และการแก้ในหน้านี้จะไม่ถูกบันทึก';
  }
}

init().catch((error) => { $('error').textContent = `โหลดหน้าไม่ได้: ${error.message}`; });
