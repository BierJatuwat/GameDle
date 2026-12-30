// The game master's page. It edits content in the shape of its files and asks the server for every
// judgement: issues, strengths, what a route holds at a stage, auto placement and test fights.

import { may, why } from './who.js';
import { enemyLook, loadLooks, looks } from './looks.js';
import { itemMaker } from './maker.js';

const $ = (id) => document.getElementById(id);
const el = (tag, props = {}, ...children) => {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (key.startsWith('data-') || key.startsWith('aria-')) node.setAttribute(key, value);
    else node[key] = value;
  }
  node.append(...children.flat().filter((c) => c !== null && c !== undefined && c !== false));
  return node;
};
const svg = (tag, attrs = {}, ...children) => {
  const node = document.createElementNS('http://www.w3.org/2000/svg', tag);
  for (const [key, value] of Object.entries(attrs)) node.setAttribute(key, value);
  node.append(...children);
  return node;
};
const icon = (name) => el('span', { className: 'icon', textContent: name, 'aria-hidden': 'true' });
const button = (label, onclick, props = {}) => el('button', { type: 'button', onclick, ...props }, label);
const copy = (value) => JSON.parse(JSON.stringify(value));
const number = (n) => n.toLocaleString('en-US');

const COLS = 7;
const ENEMY_ROWS = [7, 6, 5, 4];
const PARTY_CELLS = [[3, 3], [2, 3], [4, 3], [3, 2]];
const HEAL_DEFAULT = 3000;

let server = null; // { gm, enemies }
let draft = { encounters: [], route: null, campaigns: [] };
const revisions = new Map(); // file -> revision it was read at
const saved = new Map(); // file -> JSON as read
let undoStack = [];
let redoStack = [];
let preview = null;
let builds = [];
let tab = 'encounters';
const sel = { encounter: null, campaign: null, level: 1, wave: 0, entry: 0, segment: 0, stage: 1, chartStage: 1 };
const play = { party: [{ build: null, col: 3, row: 3 }], mode: 'campaign', stage: 0, routeStage: 1, choice: 0, seed: 1, results: null, rounds: null, cancel: false };

// ---- files, history, saving ----

const fileOf = (kind, data) => (kind === 'route' ? 'route.json' : `${kind}/${data.id}.json`);

function files() {
  const all = new Map();
  for (const e of draft.encounters) all.set(fileOf('encounters', e), { kind: 'encounters', data: e });
  if (draft.route) all.set('route.json', { kind: 'route', data: draft.route });
  for (const c of draft.campaigns) all.set(fileOf('campaigns', c), { kind: 'campaigns', data: c });
  return all;
}

const dirtyFiles = () => [...files()].filter(([file, f]) => saved.get(file) !== JSON.stringify(f.data));

function commit(change) {
  const before = JSON.stringify(draft);
  change();
  if (JSON.stringify(draft) === before) return render();
  undoStack.push(before);
  if (undoStack.length > 200) undoStack.shift();
  redoStack = [];
  render();
  requestPreview();
}

function travel(from, to) {
  if (!from.length) return;
  to.push(JSON.stringify(draft));
  draft = JSON.parse(from.pop());
  render();
  requestPreview();
}

// A file that is gone from the server is gone from the history too.
function forget(kind, id) {
  const drop = (text) => {
    const state = JSON.parse(text);
    state[kind] = state[kind].filter((x) => x.id !== id);
    return JSON.stringify(state);
  };
  undoStack = undoStack.map(drop);
  redoStack = redoStack.map(drop);
}

async function send(method, url, body) {
  const response = await fetch(url, {
    method,
    headers: { 'Content-Type': 'application/json', 'X-GM': '1' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  return { status: response.status, ok: response.ok, body: await response.json().catch(() => ({})) };
}

function ask(text, choices) {
  const dialog = $('ask');
  $('askText').textContent = text;
  return new Promise((done) => {
    let answer = null;
    $('askButtons').replaceChildren(...choices.map(([value, label, className]) =>
      el('button', { className: className ?? '', onclick: () => { answer = value; } }, label)));
    dialog.addEventListener('close', () => done(answer), { once: true });
    dialog.showModal();
  });
}

const urlOf = (kind, data) => (kind === 'route' ? '/api/gm/route' : `/api/gm/${kind}/${data.id}`);

async function save() {
  let count = 0;
  for (const [file, { kind, data }] of dirtyFiles()) {
    const answer = await send('PUT', urlOf(kind, data), { revision: revisions.get(file) ?? '', data });
    if (answer.ok) {
      revisions.set(file, answer.body.revision);
      saved.set(file, JSON.stringify(data));
      count++;
    } else if (answer.status === 409) {
      await conflict(file, kind, data);
    } else {
      const details = (answer.body.issues ?? []).map((i) => i.message).join('\n');
      await ask(`บันทึก ${file} ไม่ได้: ${answer.body.error ?? answer.status}\n${details}`, [['ok', 'ปิด']]);
    }
  }
  render();
  $('status').textContent = `บันทึกแล้ว ${count} ไฟล์ · commit เองด้วย git`;
}

async function conflict(file, kind, data) {
  const choice = await ask(
    `${file} ถูกแก้จากที่อื่นหลังเปิดหน้านี้ จะทำอย่างไรกับสิ่งที่คุณแก้`,
    [['later', 'ยังไม่ทำ'], ['copy', 'เก็บสำเนา'], ['reload', 'ทิ้งของฉัน โหลดใหม่', 'danger']]);
  if (choice === 'reload') await load(file);
  if (choice !== 'copy') return;
  if (kind === 'route') {
    // There is only one route, so the copy goes to the browser's downloads.
    const url = URL.createObjectURL(new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' }));
    el('a', { href: url, download: 'route-copy.json' }).click();
    URL.revokeObjectURL(url);
  } else {
    const duplicate = { ...copy(data), id: freeId(kind, `${data.id}-copy`) };
    if (kind === 'campaigns') duplicate.status = 'draft';
    draft[kind].push(duplicate);
    const answer = await send('PUT', urlOf(kind, duplicate), { revision: '', data: duplicate });
    if (answer.ok) {
      revisions.set(fileOf(kind, duplicate), answer.body.revision);
      saved.set(fileOf(kind, duplicate), JSON.stringify(duplicate));
    }
  }
  await load(file);
}

// Reads the server's content. With a file, only that one is taken again and other edits stay.
async function load(only) {
  const response = await fetch('/api/gm/content');
  const all = await response.json();
  server = { gm: all.gm, enemies: all.enemies, broken: all.broken };
  const incoming = [
    ...all.encounters.map((f) => ['encounters', f]),
    ...(all.route ? [['route', all.route]] : []),
    ...all.campaigns.map((f) => ['campaigns', f]),
  ];
  if (!only) {
    draft = { encounters: [], route: null, campaigns: [] };
    revisions.clear();
    saved.clear();
    undoStack = [];
    redoStack = [];
  } else if (only === 'route.json') {
    draft.route = null;
    saved.delete(only);
    revisions.delete(only);
  } else {
    const [kind, name] = only.split('/');
    draft[kind] = draft[kind].filter((x) => `${x.id}.json` !== name);
    saved.delete(only);
    revisions.delete(only);
  }
  for (const [kind, { revision, data }] of incoming) {
    const file = fileOf(kind, data);
    if (only && file !== only) continue;
    if (kind === 'route') draft.route = data;
    else draft[kind].push(data);
    revisions.set(file, revision);
    saved.set(file, JSON.stringify(data));
  }
  render();
  requestPreview();
}

// ---- preview, issues, chart ----

let previewTimer = 0;
let previewTurn = 0;

function requestPreview() {
  clearTimeout(previewTimer);
  previewTimer = setTimeout(async () => {
    const turn = ++previewTurn;
    const answer = await send('POST', '/api/gm/preview', { draft, level: sel.level, routeStage: sel.stage });
    if (turn !== previewTurn || !answer.ok) return;
    preview = answer.body;
    // A field being typed in is left alone; the rest of the page takes the new answer.
    if (document.activeElement?.matches('input, textarea, select')) showPreview();
    else render();
  }, 150);
}

function showPreview() {
  showIssues();
  showChart();
  markIssues();
}

const enemyName = (id) => server.enemies.find((e) => e.id === id)?.name ?? id;
const encounterName = (id) => draft.encounters.find((e) => e.id === id)?.name || id;

function showIssues() {
  const issues = [...(preview?.issues ?? [])].sort((a, b) => (a.level === 'error' ? 0 : 1) - (b.level === 'error' ? 0 : 1));
  const broken = server.broken.map((b) => el('li', { className: 'error' },
    el('p', { className: 'says', textContent: `อ่านไฟล์ ${b.file} ไม่ได้ ต้องแก้ในไฟล์: ${b.errors.join('; ')}` })));
  const rows = issues.map((i) => el('li', { className: i.level },
    button([icon(i.level === 'error' ? 'error' : 'warning'), el('span', { textContent: `${placeName(i.path)}: ${i.message}` })], () => goTo(i.path))));
  $('issues').replaceChildren(...broken, ...rows, ...(broken.length || rows.length ? [] : [el('li', { className: 'muted', textContent: 'ไม่พบข้อผิด' })]));
}

function placeName(path) {
  const [kind, id, ...rest] = path.split('/');
  if (kind === 'route') return 'ด่านปกติ';
  if (kind === 'campaigns') {
    const at = rest[0] === 'stages' ? ` ด่าน ${Number(rest[1]) + 1}` : '';
    return `แคมเปญ ${draft.campaigns.find((c) => c.id === id)?.name || id}${at}`;
  }
  return `กลุ่ม ${encounterName(id)}`;
}

function goTo(path) {
  const parts = path.split('/');
  tab = parts[0];
  if (tab === 'encounters') {
    sel.encounter = parts[1];
    if (parts[2] === 'waves') sel.wave = Number(parts[3]);
  }
  if (tab === 'campaigns') sel.campaign = parts[1];
  if (parts[1] === 'segments') sel.segment = Number(parts[2]);
  render();
  const node = markedNode(path);
  if (!node) return;
  node.scrollIntoView({ block: 'center', behavior: 'smooth' });
  node.classList.add('flash');
  setTimeout(() => node.classList.remove('flash'), 1500);
}

// The element for a path, or for the nearest thing that holds it.
function markedNode(path) {
  const parts = path.split('/');
  while (parts.length) {
    const node = $('view').querySelector(`[data-path="${CSS.escape(parts.join('/'))}"]`);
    if (node) return node;
    parts.pop();
  }
  return null;
}

function markIssues() {
  $('view').querySelectorAll('.says').forEach((n) => n.remove());
  $('view').querySelectorAll('.bad, .warned').forEach((n) => n.classList.remove('bad', 'warned'));
  for (const issue of preview?.issues ?? []) {
    const node = markedNode(issue.path);
    if (!node || (issue.path.startsWith('encounters/') && tab !== 'encounters')) continue;
    node.classList.add(issue.level === 'error' ? 'bad' : 'warned');
    node.append(el('span', { className: `says ${issue.level}`, textContent: issue.message }));
  }
}

function chartData() {
  const campaign = draft.campaigns.find((c) => c.id === sel.campaign);
  if ((tab === 'campaigns' || (tab === 'play' && play.mode !== 'route')) && campaign) {
    const strengths = preview?.campaigns[campaign.id] ?? [];
    return {
      title: `แคมเปญ ${campaign.name || campaign.id}`,
      points: strengths.map((s, i) => ({ label: i + 1, ...s, note: `${campaign.stages[i]?.name ?? ''} · Lv ${campaign.stages[i]?.level}` })),
    };
  }
  return {
    title: 'ด่านปกติ (ทางเลือกที่ HP รวมมากที่สุด)',
    points: (preview?.route ?? []).map((r) => {
      const hardest = [...r.choices].sort((a, b) => b.strength.hp - a.strength.hp)[0];
      return {
        label: r.stage, ...hardest.strength, boss: r.choices.some((c) => c.strength.boss),
        note: r.choices.map((c) => `${c.name} Lv ${c.level}: HP ${number(c.strength.hp)} / atk ${number(c.strength.atk)}`).join('\n'),
      };
    }),
  };
}

function showChart() {
  const { title, points } = chartData();
  if (!points.length) {
    $('chart').replaceChildren(el('p', { className: 'muted', textContent: 'ยังไม่มีด่านให้แสดง หรือช่วงด่านยังมีข้อผิด' }));
    return;
  }
  const plot = (name, key) => {
    const width = 370, height = 110, left = 44, bottom = 16, right = 8;
    const most = Math.max(1, ...points.map((p) => p[key]));
    const step = (width - left - right) / points.length;
    const chart = svg('svg', { viewBox: `0 0 ${width} ${height + bottom}`, role: 'img', 'aria-label': `${name}ต่อด่าน` });
    for (const share of [0, 0.5, 1]) {
      const y = 6 + (height - 6) * (1 - share);
      const label = svg('text', { x: left - 4, y: y + 4, 'text-anchor': 'end' });
      label.textContent = number(Math.round(most * share));
      chart.append(svg('line', { x1: left, x2: width, y1: y, y2: y }), label);
    }
    points.forEach((p, i) => {
      const tall = (height - 6) * (p[key] / most);
      const x = left + i * step;
      const hit = svg('rect', { class: 'hit', x, y: 0, width: step, height });
      hit.addEventListener('pointermove', (e) => tip(e, `ด่าน ${p.label}${p.boss ? ' (บอส)' : ''} · ${p.count} ตัว\nHP ${number(p.hp)} · atk ${number(p.atk)}\n${p.note}`));
      hit.addEventListener('pointerleave', () => { $('tip').hidden = true; });
      chart.append(svg('rect', { class: p.boss ? 'bar boss' : 'bar', x: x + 1, y: height - tall, width: Math.max(1, step - 2), height: tall, rx: Math.min(3, step / 3) }), hit);
      if (points.findIndex((other) => Boolean(other.boss) === Boolean(p.boss)) === i) {
        // The boss's name ends over its bar, so that it lies over the lower stages before it.
        const name = svg('text', { class: 'name', x: p.boss ? x + step : x, y: Math.max(10, height - tall - 4), 'text-anchor': p.boss ? 'end' : 'start' });
        name.textContent = p.boss ? 'บอส' : 'ทั่วไป';
        chart.append(name);
      }
      if (i === 0 || (i + 1) % Math.ceil(points.length / 10) === 0) {
        const label = svg('text', { x: x + step / 2, y: height + 13, 'text-anchor': 'middle' });
        label.textContent = p.label;
        chart.append(label);
      }
    });
    return [el('h3', { textContent: name }), chart];
  };
  const table = el('details', {}, el('summary', { textContent: 'ดูเป็นตาราง' }), el('table', {},
    el('tr', {}, ...['ด่าน', 'ตัว', 'HP รวม', 'atk รวม', 'บอส'].map((h) => el('th', { textContent: h }))),
    ...points.map((p) => el('tr', {}, ...[p.label, p.count, number(p.hp), number(p.atk), p.boss ? 'บอส' : ''].map((v) => el('td', { textContent: v }))))));
  $('chart').replaceChildren(
    el('p', { className: 'muted', textContent: title }),
    el('div', { className: 'legend' }, el('span', {}, el('i'), 'ด่านทั่วไป'), el('span', {}, el('i', { className: 'boss' }), 'ด่านบอส')),
    ...plot('HP รวม', 'hp'), ...plot('พลังโจมตีรวม', 'atk'), table);
}

function tip(event, text) {
  const node = $('tip');
  node.textContent = text;
  node.hidden = false;
  node.style.left = `${Math.min(event.clientX + 12, window.innerWidth - node.offsetWidth - 8)}px`;
  node.style.top = `${event.clientY + 12}px`;
}

// ---- fields ----

const field = (label, control) => el('label', { className: 'field' }, label, control);
const textInput = (key, value, set, props = {}) =>
  el('input', { value, 'data-k': key, onchange: (e) => set(e.target.value), ...props });
const numberInput = (key, value, set, props = {}) => el('input', {
  type: 'number', value, 'data-k': key,
  onchange: (e) => set(Number.isFinite(e.target.valueAsNumber) ? Math.round(e.target.valueAsNumber) : value), ...props,
});
const select = (key, value, options, set) => {
  const node = el('select', { 'data-k': key, onchange: (e) => set(e.target.value) },
    ...options.map(([v, label]) => el('option', { value: v, textContent: label })));
  if (!options.some(([v]) => String(v) === String(value))) node.prepend(el('option', { value, textContent: `${value || '—'} (ไม่พบ)` }));
  node.value = value;
  return node;
};
const encounterOptions = () => draft.encounters.map((e) => [e.id, e.name || e.id]);

function freeId(kind, wanted) {
  const taken = new Set(draft[kind].map((x) => x.id));
  let id = wanted.toLowerCase().replace(/[^a-z0-9-]/g, '-').slice(0, 60) || 'new';
  for (let n = 2; taken.has(id); n++) id = `${wanted.slice(0, 58)}-${n}`;
  return id;
}

async function remove(kind, item, label) {
  const file = fileOf(kind, item);
  const onDisk = saved.has(file);
  const sure = await ask(`ลบ${label} "${item.name || item.id}"?${onDisk ? ' ไฟล์จะถูกลบทันที กู้ได้จาก git เท่านั้น' : ''}`,
    [['no', 'ยกเลิก'], ['yes', 'ลบ', 'danger']]);
  if (sure !== 'yes') return;
  if (onDisk) {
    const answer = await send('DELETE', `/api/gm/${kind}/${item.id}?revision=${revisions.get(file)}`);
    if (!answer.ok) {
      await ask(`ลบไม่ได้: ${answer.body.error ?? answer.status}`, [['ok', 'ปิด']]);
      return;
    }
    saved.delete(file);
    revisions.delete(file);
    draft[kind] = draft[kind].filter((x) => x.id !== item.id);
    forget(kind, item.id);
    render();
    requestPreview();
  } else {
    commit(() => { draft[kind] = draft[kind].filter((x) => x.id !== item.id); });
  }
}

function sidebar(kind, chosen, pick, create, badges) {
  const list = el('ul', { className: 'list' }, ...draft[kind].map((item) => {
    const errors = (preview?.issues ?? []).some((i) => i.level === 'error' && (i.path === `${kind}/${item.id}` || i.path.startsWith(`${kind}/${item.id}/`)));
    return el('li', {}, button([el('span', { textContent: item.name || item.id }),
      el('span', {}, ...(errors ? [el('span', { className: 'badge error', textContent: 'ผิด' })] : []), ...badges(item))],
    () => { pick(item.id); render(); requestPreview(); }, { className: item.id === chosen ? 'on' : '' }));
  }));
  return el('div', {}, button([icon('add'), 'สร้างใหม่'], create), list);
}

// ---- tab 1: encounters ----

function encountersView() {
  if (!draft.encounters.some((e) => e.id === sel.encounter)) sel.encounter = draft.encounters[0]?.id ?? null;
  const group = draft.encounters.find((e) => e.id === sel.encounter);
  const create = () => commit(() => {
    const id = freeId('encounters', 'group');
    draft.encounters.push({ formatVersion: 1, id, name: 'กลุ่มใหม่', note: '', waves: [{ enterWhenLeft: 0, enemies: [] }] });
    Object.assign(sel, { encounter: id, wave: 0, entry: 0 });
  });
  const side = sidebar('encounters', sel.encounter, (id) => Object.assign(sel, { encounter: id, wave: 0, entry: 0 }), create,
    (e) => [el('span', { className: 'badge', textContent: `${preview?.encounters[e.id]?.count ?? 0} ตัว` }),
      ...(preview?.encounters[e.id]?.boss ? [el('span', { className: 'badge boss', textContent: 'บอส' })] : [])]);
  return el('div', { className: 'split' }, side, group ? encounterEditor(group) : el('p', { className: 'muted', textContent: 'ยังไม่มีกลุ่มมอน' }));
}

function encounterEditor(group) {
  sel.wave = Math.min(sel.wave, Math.max(0, group.waves.length - 1));
  const path = `encounters/${group.id}`;
  const uses = preview?.uses[group.id] ?? [];
  const onDisk = saved.has(fileOf('encounters', group));
  const rename = (value) => commit(() => {
    group.id = freeId('encounters', value);
    sel.encounter = group.id;
  });
  const head = el('div', { className: 'card', 'data-path': path },
    el('div', { className: 'row' },
      field('ชื่อกลุ่ม', textInput('name', group.name, (v) => commit(() => { group.name = v; }))),
      field(onDisk ? 'id (บันทึกแล้ว เปลี่ยนไม่ได้)' : 'id', textInput('id', group.id, rename, { disabled: onDisk })),
      field('โน้ต', textInput('note', group.note, (v) => commit(() => { group.note = v; }))),
      button([icon('content_copy'), 'คัดลอก'], () => commit(() => {
        const id = freeId('encounters', `${group.id}-copy`);
        draft.encounters.push({ ...copy(group), id, name: `${group.name} (สำเนา)` });
        sel.encounter = id;
      })),
      button([icon('delete'), 'ลบ'], () => remove('encounters', group, 'กลุ่ม'),
        { className: 'danger', disabled: uses.length > 0 || (onDisk && (!server.gm || !may('owner'))), title: uses.length ? 'กำลังถูกใช้อยู่ ลบไม่ได้' : onDisk ? why('owner') : '' })),
    el('p', { className: 'muted' }, 'ถูกใช้ที่: ', ...(uses.length
      ? uses.map((u) => button(placeName(u) + useDetail(u), () => goTo(u))) : ['ยังไม่ถูกใช้'])));

  const waves = group.waves.map((wave, w) => waveEditor(group, wave, w));
  const addWave = button([icon('add'), 'เพิ่มระลอก'], () => commit(() => {
    group.waves.push({ enterWhenLeft: 0, enemies: [] });
    sel.wave = group.waves.length - 1;
    sel.entry = 0;
  }));

  const level = field('ดูค่าที่เลเวล', numberInput('level', sel.level, (v) => {
    sel.level = Math.max(1, Math.min(100, v));
    render();
    requestPreview();
  }, { min: 1, max: 100 }));
  const cards = el('div', { className: 'cards' }, ...server.enemies.map((e) => {
    const look = enemyLook(e.id);
    const mark = el('span', { textContent: look.mark });
    mark.style.color = look.stroke ?? '';
    const role = { Frontline: 'แนวหน้า', KeepDistance: 'ยืนยิง', Flanker: 'ตีข้าง', GuardBack: 'คุ้มกัน' }[e.behavior] ?? e.behavior;
    return button([
      el('b', {}, mark, e.name, e.boss ? el('span', { className: 'badge boss', textContent: 'บอส' }) : null),
      el('small', { textContent: `${role} · ระยะ ${e.range}${e.skills.length ? ` · สกิล ${e.skills.join(', ')}` : ''}` }),
      el('small', { textContent: `Lv ${sel.level}: HP ${number(e.hp[sel.level - 1])} · atk ${number(e.atk[sel.level - 1])}` }),
      el('small', { textContent: look.about || e.about }),
    ], () => commit(() => {
      const wave = group.waves[sel.wave] ?? (group.waves[0] = { enterWhenLeft: 0, enemies: [] });
      const same = wave.enemies.findIndex((x) => x.enemy === e.id);
      if (same >= 0) {
        wave.enemies[same].count++;
        sel.entry = same;
      } else {
        wave.enemies.push({ enemy: e.id, count: 1, levelOffset: 0, hpScaleBp: 10000, atkScaleBp: 10000, variant: 'normal' });
        sel.entry = wave.enemies.length - 1;
      }
    }), { className: 'enemy' });
  }));

  return el('div', {}, head, ...waves, addWave,
    el('div', { className: 'card' }, el('div', { className: 'row' }, el('h2', { textContent: 'เลือกมอนเข้าระลอกที่เลือก' }), level), cards));
}

function useDetail(path) {
  const parts = path.split('/');
  if (parts[0] !== 'route') return '';
  const list = draft.route?.[parts[1]]?.[Number(parts[2])];
  if (!list) return '';
  return parts[1] === 'segments' ? ` ${list.from}–${list.to}` : ` ด่าน ${list.stage}`;
}

function waveEditor(group, wave, w) {
  const path = `encounters/${group.id}/waves/${w}`;
  const chosen = w === sel.wave;
  const pick = () => { if (sel.wave !== w) { sel.wave = w; sel.entry = 0; render(); } };
  const rows = wave.enemies.map((entry, i) => {
    const percent = (key, label) => field(label, numberInput(`${w}.${i}.${key}`, entry[key] / 100,
      (v) => commit(() => { entry[key] = v * 100; }), { min: 1, max: 10000 }));
    return el('div', { className: 'row', 'data-path': `${path}/enemies/${i}` },
      button(enemyName(entry.enemy), () => { sel.wave = w; sel.entry = i; render(); },
        { className: chosen && sel.entry === i ? 'on' : '', title: 'เลือกเพื่อวางบนกระดาน' }),
      field('จำนวน', numberInput(`${w}.${i}.count`, entry.count, (v) => commit(() => {
        entry.count = Math.max(1, Math.min(60, v));
        if (entry.cells) entry.cells = entry.cells.slice(0, entry.count);
      }), { min: 1, max: 60 })),
      field('เลเวล ±', numberInput(`${w}.${i}.lv`, entry.levelOffset, (v) => commit(() => { entry.levelOffset = v; }))),
      percent('hpScaleBp', 'HP %'), percent('atkScaleBp', 'atk %'),
      el('span', { className: 'muted', textContent: `วางแล้ว ${entry.cells?.length ?? 0}/${entry.count}` }),
      button(icon('close'), () => commit(() => { wave.enemies.splice(i, 1); sel.entry = 0; }), { 'aria-label': 'เอาออก' }));
  });
  return el('div', { className: 'card', 'data-path': path, onpointerdown: (e) => { if (e.target.classList.contains('card')) pick(); } },
    el('div', { className: 'row' },
      button(`ระลอกที่ ${w + 1}`, pick, { className: chosen ? 'on' : '' }),
      w === 0 ? el('span', { className: 'muted', textContent: 'อยู่บนสนามตั้งแต่เริ่ม' })
        : field('เข้าเมื่อศัตรูเหลือไม่เกิน', numberInput(`${w}.left`, wave.enterWhenLeft, (v) => commit(() => { wave.enterWhenLeft = Math.max(0, v); }), { min: 0 })),
      group.waves.length > 1 ? button([icon('delete'), 'ลบระลอก'], () => commit(() => { group.waves.splice(w, 1); sel.wave = 0; })) : null),
    ...rows,
    rows.length ? null : el('p', { className: 'muted', textContent: 'กดการ์ดมอนด้านล่างเพื่อเพิ่ม' }),
    chosen ? board(group, wave, w) : null);
}

function board(group, wave, w) {
  const R = 28;
  const WIDE = Math.sqrt(3) * R;
  const centre = (col, row) => ({
    x: WIDE * (col + 0.5 * (row & 1)) + WIDE / 2 + 4,
    y: R * 1.5 * (ENEMY_ROWS[0] - row) + R + 4,
  });
  const root = svg('svg', { class: 'hexes', viewBox: `0 0 ${Math.ceil(WIDE * (COLS + 0.5)) + 8} ${Math.ceil(R * (1.5 * ENEMY_ROWS.length + 0.5)) + 8}`, 'aria-label': 'กระดานฝั่งศัตรู แถวล่างอยู่ใกล้ผู้เล่น' });
  const at = (col, row) => wave.enemies.flatMap((e, i) => (e.cells ?? []).map((c, n) => ({ c, i, n }))).find((t) => t.c.col === col && t.c.row === row);
  const cellUnder = (event) => {
    const node = document.elementFromPoint(event.clientX, event.clientY);
    return node?.dataset?.col === undefined ? null : { col: Number(node.dataset.col), row: Number(node.dataset.row) };
  };
  for (const row of ENEMY_ROWS) {
    for (let col = 0; col < COLS; col++) {
      const { x, y } = centre(col, row);
      const points = [0, 1, 2, 3, 4, 5].map((i) => {
        const a = (Math.PI / 180) * (60 * i - 30);
        return `${x + (R - 2) * Math.cos(a)},${y + (R - 2) * Math.sin(a)}`;
      }).join(' ');
      const hex = svg('polygon', { points, 'data-col': col, 'data-row': row });
      hex.addEventListener('click', () => {
        const entry = wave.enemies[sel.entry];
        if (entry && !at(col, row) && (entry.cells?.length ?? 0) < entry.count) {
          commit(() => { entry.cells = [...(entry.cells ?? []), { col, row }]; });
        }
      });
      root.append(hex);
    }
  }
  wave.enemies.forEach((entry, i) => (entry.cells ?? []).forEach((cell, n) => {
    if (!ENEMY_ROWS.includes(cell.row)) return;
    const { x, y } = centre(cell.col, cell.row);
    const look = enemyLook(entry.enemy);
    const label = svg('text', { x, y });
    label.textContent = enemyName(entry.enemy).slice(0, 3);
    const token = svg('g', { class: i === sel.entry ? 'token' : 'token other' },
      svg('circle', { cx: x, cy: y, r: R * 0.6, fill: look.fill ?? 'var(--unknown)', stroke: look.stroke ?? 'var(--unknown-line)' }), label);
    // Drag to another cell; a press without moving takes it off the board.
    token.addEventListener('pointerdown', (down) => {
      down.preventDefault();
      addEventListener('pointerup', (up) => {
        const to = cellUnder(up);
        const still = Math.hypot(up.clientX - down.clientX, up.clientY - down.clientY) < 6;
        if (still) commit(() => { entry.cells.splice(n, 1); });
        else if (to && !at(to.col, to.row)) commit(() => { entry.cells[n] = to; });
      }, { once: true });
    });
    // A token lets the pointer through to the hex under it while it is being dropped.
    token.addEventListener('pointerdown', () => {
      token.style.pointerEvents = 'none';
      addEventListener('pointerup', () => { token.style.pointerEvents = ''; }, { once: true });
    });
    root.append(token);
  }));
  const arrange = async () => {
    const answer = await send('POST', '/api/gm/arrange', { draft, encounter: group.id, wave: w });
    if (!answer.ok) return void ask(answer.body.error ?? 'จัดตำแหน่งไม่ได้', [['ok', 'ปิด']]);
    commit(() => wave.enemies.forEach((e, i) => { e.cells = answer.body.cells[i]; }));
  };
  return el('div', {},
    el('p', { className: 'muted', textContent: 'กดช่องว่างเพื่อวางมอนที่เลือก ลากเพื่อย้าย กดตัวมอนเพื่อเอาออก ตัวที่ไม่ได้วางจะเกิดตามกติกาตอนสู้ แถวล่างสุดใกล้ผู้เล่น' }),
    root,
    el('div', { className: 'row' },
      button([icon('auto_fix_high'), 'จัดให้อัตโนมัติ'], arrange),
      button('ล้างตำแหน่ง', () => commit(() => wave.enemies.forEach((e) => { delete e.cells; })))));
}

// ---- tab 2: route ----

function routeView() {
  const route = draft.route;
  if (!route) {
    const broken = server.broken.some((b) => b.file === 'route.json');
    return el('div', { className: 'card' }, el('p', { textContent: broken ? 'ไฟล์ route.json อ่านไม่ได้ ต้องแก้ในไฟล์ก่อน' : 'ยังไม่มีด่านปกติ' }),
      broken ? null : button([icon('add'), 'สร้างด่านปกติ'], () => commit(() => {
        draft.route = { formatVersion: 1, segments: [{ from: 1, to: 10, choices: [newChoice()] }], overrides: [] };
      })));
  }
  sel.segment = Math.min(sel.segment, route.segments.length - 1);
  const strip = el('div', { className: 'strip' }, ...route.segments.map((s, i) => {
    const node = button([el('b', { textContent: `${s.from}–${s.to}` }), el('small', { textContent: `${s.choices.length} ทาง` })],
      () => { sel.segment = i; render(); }, { className: i === sel.segment ? 'on' : '' });
    node.style.flex = `${Math.max(1, s.to - s.from + 1)} 1 0`;
    return node;
  }));

  const segment = route.segments[sel.segment];
  const i = sel.segment;
  const next = route.segments[i + 1];
  const previous = route.segments[i - 1];
  const segmentCard = segment && el('div', { className: 'card', 'data-path': `route/segments/${i}` },
    el('div', { className: 'row' },
      el('h2', { textContent: `ช่วงที่ ${i + 1}` }),
      field('จากด่าน', numberInput('from', segment.from, (v) => commit(() => {
        segment.from = v;
        if (previous) previous.to = v - 1;
      }), { disabled: !previous && segment.from === 1 })),
      field('ถึงด่าน', numberInput('to', segment.to, (v) => commit(() => {
        segment.to = v;
        if (next) next.from = v + 1;
      }))),
      button('แยกครึ่ง', () => commit(() => {
        const middle = Math.floor((segment.from + segment.to) / 2);
        route.segments.splice(i + 1, 0, { from: middle + 1, to: segment.to, choices: copy(segment.choices) });
        segment.to = middle;
      }), { disabled: segment.to <= segment.from }),
      button('รวมกับช่วงถัดไป', () => commit(() => {
        segment.to = next.to;
        route.segments.splice(i + 1, 1);
      }), { disabled: !next }),
      button('เพิ่มช่วงท้าย', () => commit(() => {
        const last = route.segments.at(-1);
        route.segments.push({ from: last.to + 1, to: last.to + 10, choices: copy(last.choices) });
        sel.segment = route.segments.length - 1;
      })),
      button([icon('delete'), 'ลบช่วง'], () => commit(() => {
        if (previous) previous.to = segment.to;
        else next.from = segment.from;
        route.segments.splice(i, 1);
        sel.segment = Math.max(0, i - 1);
      }), { disabled: route.segments.length < 2 })),
    choicesEditor(segment.choices, `route/segments/${i}`));

  const overrides = el('div', { className: 'card' },
    el('div', { className: 'row' }, el('h2', { textContent: 'ด่านเดี่ยว (บอส)' }),
      button([icon('add'), 'เพิ่มด่านบอส'], () => commit(() => {
        const taken = new Set(route.overrides.map((o) => o.stage));
        let stage = segment?.to ?? 10;
        while (taken.has(stage) && stage > 1) stage--;
        route.overrides.push({ stage, choices: [{ ...newChoice(), name: 'บอส' }] });
      }))),
    ...route.overrides.map((one, n) => el('div', { className: 'card', 'data-path': `route/overrides/${n}` },
      el('div', { className: 'row' },
        field('ด่านที่', numberInput(`o${n}`, one.stage, (v) => commit(() => { one.stage = v; }), { min: 1 })),
        button([icon('delete'), 'ลบด่านเดี่ยว'], () => commit(() => { route.overrides.splice(n, 1); }))),
      choicesEditor(one.choices, `route/overrides/${n}`))),
    route.overrides.length ? null : el('p', { className: 'muted', textContent: 'ยังไม่มี' }));

  const picked = preview?.picked;
  const sample = el('div', { className: 'card' },
    el('div', { className: 'row' }, el('h2', { textContent: 'ตัวอย่างด่าน' }),
      field('เลขด่าน', numberInput('sample', sel.stage, (v) => { sel.stage = Math.max(1, v); requestPreview(); }, { min: 1 }))),
    picked && picked.stage === sel.stage ? el('div', {},
      el('p', { className: 'muted', textContent: picked.mapped === picked.stage ? '' : `เกินช่วงสุดท้าย: ใช้รูปแบบของด่าน ${picked.mapped} แต่เลเวลตามเลขด่านจริง` }),
      ...picked.choices.map((c) => el('p', { textContent: `${c.name}: ${encounterName(c.encounter)} · Lv ${c.level} · ${c.strength.count} ตัว · HP รวม ${number(c.strength.hp)} · atk รวม ${number(c.strength.atk)}` })))
      : el('p', { className: 'muted', textContent: 'รอคำนวณ หรือช่วงด่านยังมีข้อผิด' }));

  return el('div', { 'data-path': 'route' }, strip, segmentCard, overrides, sample);
}

const newChoice = () => ({ name: 'ทางที่ 1', encounter: draft.encounters[0]?.id ?? '', levelOffset: 0 });

function choicesEditor(choices, path) {
  return el('div', {}, ...choices.map((c, j) => el('div', { className: 'row', 'data-path': `${path}/choices/${j}` },
    field('ชื่อทางเลือก', textInput(`${path}.${j}.n`, c.name, (v) => commit(() => { c.name = v; }))),
    field('กลุ่มมอน', select(`${path}.${j}.e`, c.encounter, encounterOptions(), (v) => commit(() => { c.encounter = v; }))),
    field('เลเวล ±', numberInput(`${path}.${j}.l`, c.levelOffset, (v) => commit(() => { c.levelOffset = v; }))),
    button(icon('close'), () => commit(() => { choices.splice(j, 1); }), { disabled: choices.length < 2, 'aria-label': 'เอาออก' }))),
  button([icon('add'), 'เพิ่มทางเลือก'], () => commit(() => {
    choices.push({ ...newChoice(), name: `ทางที่ ${choices.length + 1}` });
  }), { disabled: choices.length >= 3 }));
}

// ---- tab 3: campaigns ----

const bulk = { count: 3, encounter: '', level: 1, step: 1 };
let dragged = null;

function campaignsView() {
  if (!draft.campaigns.some((c) => c.id === sel.campaign)) sel.campaign = draft.campaigns[0]?.id ?? null;
  const campaign = draft.campaigns.find((c) => c.id === sel.campaign);
  const create = () => commit(() => {
    const id = freeId('campaigns', 'campaign');
    draft.campaigns.push({ formatVersion: 1, id, name: 'แคมเปญใหม่', description: '', author: '', status: 'draft', partyMin: 1, partyMax: 4, recommendedLevel: 1, stages: [] });
    sel.campaign = id;
  });
  const side = sidebar('campaigns', sel.campaign, (id) => { sel.campaign = id; }, create,
    (c) => [el('span', { className: `badge ${c.status}`, textContent: c.status === 'published' ? 'เผยแพร่' : 'ร่าง' })]);
  return el('div', { className: 'split' }, side, campaign ? campaignEditor(campaign) : el('p', { className: 'muted', textContent: 'ยังไม่มีแคมเปญ' }));
}

function campaignEditor(c) {
  const path = `campaigns/${c.id}`;
  const onDisk = saved.has(fileOf('campaigns', c));
  const set = (key) => (v) => commit(() => { c[key] = v; });
  const head = el('div', { className: 'card', 'data-path': path },
    el('div', { className: 'row' },
      field('ชื่อ', textInput('cname', c.name, set('name'))),
      field(onDisk ? 'id (บันทึกแล้ว เปลี่ยนไม่ได้)' : 'id', textInput('cid', c.id, (v) => commit(() => {
        c.id = freeId('campaigns', v);
        sel.campaign = c.id;
      }), { disabled: onDisk })),
      field('ผู้สร้าง', textInput('author', c.author, set('author'))),
      field('สถานะ', select('cstatus', c.status, [['draft', 'ร่าง'], ['published', 'เผยแพร่']], set('status')))),
    el('div', { className: 'row' }, field('คำอธิบาย', el('textarea', { value: c.description, 'data-k': 'desc', onchange: (e) => set('description')(e.target.value) }))),
    el('div', { className: 'row' },
      field('ปาร์ตี้ต่ำสุด', numberInput('pmin', c.partyMin, set('partyMin'), { min: 1, max: 4 })),
      field('ปาร์ตี้สูงสุด', numberInput('pmax', c.partyMax, set('partyMax'), { min: 1, max: 4 })),
      field('เลเวลแนะนำ', numberInput('rec', c.recommendedLevel, set('recommendedLevel'), { min: 1, max: 100 })),
      button([icon('content_copy'), 'คัดลอก'], () => commit(() => {
        const id = freeId('campaigns', `${c.id}-copy`);
        draft.campaigns.push({ ...copy(c), id, name: `${c.name} (สำเนา)`, status: 'draft' });
        sel.campaign = id;
      })),
      button([icon('delete'), 'ลบ'], () => remove('campaigns', c, 'แคมเปญ'), { className: 'danger', disabled: onDisk && (!server.gm || !may('owner')), title: onDisk ? why('owner') : '' })));

  const move = (from, to) => commit(() => {
    if (to < 0 || to >= c.stages.length) return;
    const [stage] = c.stages.splice(from, 1);
    c.stages.splice(to, 0, stage);
  });
  const stages = el('ol', { className: 'stages' }, ...c.stages.map((s, i) => {
    const boss = preview?.campaigns[c.id]?.[i]?.boss;
    const handle = el('span', { className: 'handle icon', textContent: 'drag_indicator', draggable: true, title: 'ลากเพื่อสลับลำดับ' });
    const row = el('li', { className: 'card', 'data-path': `${path}/stages/${i}` },
      el('div', { className: 'row' }, handle, el('b', { textContent: `ด่าน ${i + 1}` }),
        boss ? el('span', { className: 'badge boss', textContent: 'บอส' }) : null,
        el('span', { className: 'spacer' }),
        button(icon('arrow_upward'), () => move(i, i - 1), { disabled: i === 0, 'aria-label': 'เลื่อนขึ้น' }),
        button(icon('arrow_downward'), () => move(i, i + 1), { disabled: i === c.stages.length - 1, 'aria-label': 'เลื่อนลง' }),
        button(icon('content_copy'), () => commit(() => { c.stages.splice(i + 1, 0, copy(s)); }), { 'aria-label': 'คัดลอกด่าน' }),
        button(icon('close'), () => commit(() => { c.stages.splice(i, 1); }), { 'aria-label': 'ลบด่าน' })),
      el('div', { className: 'row' },
        field('ชื่อด่าน', textInput(`s${i}n`, s.name, (v) => commit(() => { s.name = v; }))),
        field('กลุ่มมอน', select(`s${i}e`, s.encounter, encounterOptions(), (v) => commit(() => { s.encounter = v; }))),
        field('เลเวล', numberInput(`s${i}l`, s.level, (v) => commit(() => { s.level = v; }), { min: 1, max: 100 })),
        field('ฟื้นหลังชนะ %', numberInput(`s${i}h`, s.healAfterBp / 100, (v) => commit(() => { s.healAfterBp = v * 100; }), { min: 0, max: 100 }))),
      el('div', { className: 'row' }, field('เนื้อเรื่องก่อนด่าน', el('textarea', { value: s.intro, 'data-k': `s${i}i`, onchange: (e) => commit(() => { s.intro = e.target.value; }) }))));
    handle.addEventListener('dragstart', (e) => { dragged = i; e.dataTransfer.setData('text/plain', String(i)); e.dataTransfer.setDragImage(row, 0, 0); });
    row.addEventListener('dragover', (e) => { if (dragged !== null) { e.preventDefault(); row.classList.add('over'); } });
    row.addEventListener('dragleave', () => row.classList.remove('over'));
    row.addEventListener('drop', (e) => { e.preventDefault(); const from = dragged; dragged = null; if (from !== null && from !== i) move(from, i); });
    handle.addEventListener('dragend', () => { dragged = null; });
    return row;
  }));

  const encounter = bulk.encounter || draft.encounters[0]?.id || '';
  const add = el('div', { className: 'card' }, el('div', { className: 'row' },
    el('h2', { textContent: 'เพิ่มด่าน' }),
    field('จำนวน', numberInput('bn', bulk.count, (v) => { bulk.count = Math.max(1, Math.min(100, v)); })),
    field('กลุ่มมอน', select('be', encounter, encounterOptions(), (v) => { bulk.encounter = v; })),
    field('เลเวลด่านแรก', numberInput('bl', bulk.level, (v) => { bulk.level = v; })),
    field('เลเวลเพิ่มต่อด่าน', numberInput('bs', bulk.step, (v) => { bulk.step = v; })),
    button([icon('add'), 'เพิ่ม'], () => commit(() => {
      for (let n = 0; n < bulk.count && c.stages.length < 100; n++) {
        c.stages.push({ name: `ด่าน ${c.stages.length + 1}`, intro: '', encounter: bulk.encounter || encounter, level: bulk.level + n * bulk.step, healAfterBp: HEAL_DEFAULT });
      }
    }))));
  return el('div', {}, head, stages, add);
}

// ---- tab 4: play ----

function partyMembers() {
  return play.party.map((m) => {
    const chosen = builds.find((b) => b.id === m.build) ?? builds[0];
    return { build: chosen.custom ? null : chosen.id, custom: chosen.custom ?? null, col: m.col, row: m.row };
  });
}

function playRequest(seed, replay) {
  const campaign = draft.campaigns.find((c) => c.id === sel.campaign);
  const base = { draft, party: partyMembers(), seed, replay };
  if (play.mode === 'campaign') return { ...base, mode: 'campaign', id: sel.campaign };
  if (play.mode === 'campaignStage') {
    const stage = campaign?.stages[play.stage];
    return { ...base, mode: 'encounter', id: stage?.encounter, level: stage?.level ?? 1 };
  }
  if (play.mode === 'route') return { ...base, mode: 'route', stage: play.routeStage, choice: play.choice };
  return { ...base, mode: 'encounter', id: sel.encounter, level: sel.level };
}

async function run() {
  const request = playRequest(play.seed, null);
  const answer = await send('POST', '/api/gm/play', request);
  play.rounds = null;
  play.results = answer.ok ? { request, response: answer.body } : { error: answer.body.error ?? String(answer.status) };
  render();
}

async function tenRounds() {
  play.cancel = false;
  play.results = null;
  const rounds = play.rounds = { done: 0, won: 0, running: true, error: null };
  render();
  for (let n = 0; n < 10 && !play.cancel; n++) {
    const answer = await send('POST', '/api/gm/play', playRequest(play.seed + n, null));
    if (play.rounds !== rounds) return;
    if (!answer.ok) {
      rounds.error = answer.body.error ?? String(answer.status);
      break;
    }
    rounds.done++;
    if (answer.body.stages[0].outcome === 'victory') rounds.won++;
    render();
  }
  rounds.running = false;
  render();
}

// The replay page is shown over this one, so nothing edited here is left behind.
async function replay(index) {
  const answer = await send('POST', '/api/gm/play', { ...play.results.request, replay: index });
  if (!answer.ok) return void ask(answer.body.error ?? 'เปิด replay ไม่ได้', [['ok', 'ปิด']]);
  localStorage.setItem('gm-replay', JSON.stringify({ title: answer.body.stages[index].name, fight: answer.body.replay }));
  $('replayFrame').src = `index.html?n=${Date.now()}#replay`;
  $('replay').showModal();
}

function playView() {
  if (!draft.campaigns.some((c) => c.id === sel.campaign)) sel.campaign = draft.campaigns[0]?.id ?? null;
  if (!draft.encounters.some((e) => e.id === sel.encounter)) sel.encounter = draft.encounters[0]?.id ?? null;
  const campaign = draft.campaigns.find((c) => c.id === sel.campaign);
  const party = el('div', { className: 'card' },
    el('h2', { textContent: 'ทีมทดสอบ' }),
    ...play.party.map((m, i) => el('div', { className: 'row' },
      field(`ตัวที่ ${i + 1}`, select(`pb${i}`, m.build ?? builds[0].id, builds.map((b) => [b.id, b.label]), (v) => { m.build = v; })),
      field('คอลัมน์ 0–6', numberInput(`pc${i}`, m.col, (v) => { m.col = v; }, { min: 0, max: 6 })),
      field('แถว 0–3 (3 = หน้าสุด)', numberInput(`pr${i}`, m.row, (v) => { m.row = v; }, { min: 0, max: 3 })),
      play.party.length > 1 ? button(icon('close'), () => { play.party.splice(i, 1); render(); }, { 'aria-label': 'เอาออก' }) : null)),
    button([icon('person_add'), 'เพิ่มตัวละคร'], () => {
      const [col, row] = PARTY_CELLS[play.party.length];
      play.party.push({ build: null, col, row });
      render();
    }, { disabled: play.party.length >= 4 }));

  const modes = [['campaign', 'ทั้งแคมเปญ'], ['campaignStage', 'ด่านเดียวของแคมเปญ'], ['route', 'ด่านปกติ'], ['encounter', 'กลุ่มมอน']];
  const target = [];
  if (play.mode.startsWith('campaign')) {
    target.push(field('แคมเปญ', select('tc', sel.campaign ?? '', draft.campaigns.map((c) => [c.id, c.name || c.id]), (v) => { sel.campaign = v; play.stage = 0; render(); requestPreview(); })));
  }
  if (play.mode === 'campaignStage') {
    target.push(field('ด่าน', select('ts', play.stage, (campaign?.stages ?? []).map((s, i) => [i, `${i + 1}. ${s.name}`]), (v) => { play.stage = Number(v); })));
  }
  if (play.mode === 'route') {
    target.push(field('เลขด่าน', numberInput('rs', play.routeStage, (v) => { play.routeStage = Math.max(1, v); }, { min: 1 })),
      field('ทางเลือกที่', numberInput('rc', play.choice + 1, (v) => { play.choice = Math.max(1, Math.min(3, v)) - 1; }, { min: 1, max: 3 })));
  }
  if (play.mode === 'encounter') {
    target.push(field('กลุ่มมอน', select('te', sel.encounter ?? '', encounterOptions(), (v) => { sel.encounter = v; })),
      field('เลเวล', numberInput('tl', sel.level, (v) => { sel.level = Math.max(1, Math.min(100, v)); requestPreview(); }, { min: 1, max: 100 })));
  }
  const running = play.rounds?.running;
  const controls = el('div', { className: 'card' },
    el('div', { className: 'row' },
      field('ลองอะไร', select('tm', play.mode, modes, (v) => { play.mode = v; play.results = play.rounds = null; render(); })),
      ...target,
      field('seed', numberInput('seed', play.seed, (v) => { play.seed = Math.max(0, v); }, { min: 0 }))),
    el('div', { className: 'row' },
      button([icon('play_arrow'), 'รัน'], run, { className: 'primary', disabled: running }),
      button('ลอง 10 รอบ', tenRounds, { disabled: running || play.mode === 'campaign', title: play.mode === 'campaign' ? 'ใช้กับด่านเดียว' : '' }),
      running ? button('ยกเลิก', () => { play.cancel = true; }) : null),
    el('p', { className: 'muted', textContent: 'ลองได้เลยโดยยังไม่ต้องบันทึก' }));

  let outcome = null;
  if (play.rounds) {
    outcome = el('div', { className: 'card' }, el('p', { textContent: `ชนะ ${play.rounds.won} จาก ${play.rounds.done} รอบ${play.rounds.running ? ' (กำลังรัน…)' : play.rounds.done < 10 ? ' (หยุดก่อนครบ)' : ''}` }),
      play.rounds.error ? el('p', { className: 'says', textContent: play.rounds.error }) : null);
  } else if (play.results?.error) {
    outcome = el('div', { className: 'card bad' }, el('p', { textContent: play.results.error }));
  } else if (play.results) {
    const { response, request } = play.results;
    const total = request.mode === 'campaign' ? (campaign?.stages.length ?? response.stages.length) : 1;
    outcome = el('div', { className: 'card' },
      el('p', { textContent: request.mode === 'campaign'
        ? (response.completed ? `จบแคมเปญ ${response.stages.length}/${total} ด่าน` : `แพ้ที่ด่าน ${response.stages.length}/${total}`)
        : (response.completed || response.stages[0].outcome === 'victory' ? 'ชนะ' : 'แพ้') }),
      el('table', {},
        el('tr', {}, ...['ด่าน', 'ผล', 'เวลา (วิ)', 'HP ที่เหลือ', ''].map((h) => el('th', { textContent: h }))),
        ...response.stages.map((s, i) => el('tr', {},
          el('td', { textContent: s.name }),
          el('td', { textContent: s.outcome === 'victory' ? 'ชนะ' : s.reason === 'timeout' ? 'แพ้ (หมดเวลา)' : 'แพ้' }),
          el('td', { textContent: (s.durationMs / 1000).toFixed(1) }),
          el('td', { textContent: s.members.map((m) => `${m.name} ${number(Math.max(0, m.hp))}/${number(m.maxHp)}`).join(' · ') }),
          el('td', {}, button('ดู replay', () => replay(i)))))));
  }
  return el('div', {}, party, controls, outcome);
}

// ---- page ----

function render() {
  const focus = document.activeElement?.dataset?.k;
  for (const b of $('tabs').children) b.classList.toggle('on', b.dataset.tab === tab);
  // The items tab keeps itself: the stage tools around the others are not about items.
  const items = tab === 'items';
  document.querySelector('main.gm').hidden = items;
  $('maker').hidden = !items;
  for (const id of ['undo', 'redo', 'save']) $(id).hidden = items;
  if (items) {
    itemMaker($('maker'));
    return;
  }
  const view = { encounters: encountersView, route: routeView, campaigns: campaignsView, play: playView }[tab];
  $('view').replaceChildren(view());
  if (focus) $('view').querySelector(`[data-k="${CSS.escape(focus)}"]`)?.focus();
  $('undo').disabled = !undoStack.length;
  $('redo').disabled = !redoStack.length;
  const dirty = dirtyFiles().length;
  $('save').disabled = !server.gm || !dirty || !may('gm');
  $('save').title = why('gm');
  $('status').textContent = dirty ? `ยังไม่บันทึก ${dirty} ไฟล์` : 'บันทึกครบแล้ว';
  $('banner').hidden = server.gm;
  $('banner').textContent = 'อ่านอย่างเดียว: ปิดแล้วเปิดใหม่ด้วย --gm --content <path> จึงจะบันทึกหรือลบได้';
  showPreview();
}

// What the game has and data/definitions/looks/ says nothing of: shown with a spare look until it does.
function showMissingLooks() {
  const kinds = { enemy: 'ศัตรู', group: 'กลุ่มศัตรู', companion: 'คู่หู', weapon: 'อาวุธ', class: 'อาชีพ' };
  const lines = looks.missing.map((m) => `${kinds[m.kind] ?? m.kind} ${m.id === m.name ? m.id : `${m.name} (${m.id})`}`);
  const said = [looks.problem, lines.length ? `ยังไม่มีหน้าตา (ใช้หน้าตาสำรอง): ${lines.join(', ')}` : null].filter(Boolean);
  $('no-looks').textContent = said.join(' · ');
  $('no-looks').hidden = said.length === 0;
}

async function init() {
  const tests = await (await fetch('/api/test-builds')).json();
  builds = tests.map((b) => ({ id: b.id, label: `ทดสอบ: ${b.id}` }));
  const mine = JSON.parse(localStorage.getItem('build') ?? 'null');
  if (mine) builds.unshift({ id: '__mine', label: `Build ของฉัน: ${mine.name}`, custom: mine });
  await Promise.all([load(), loadLooks()]);
  showMissingLooks();
  render();
  $('tabs').addEventListener('click', (e) => {
    if (!e.target.dataset.tab) return;
    tab = e.target.dataset.tab;
    render();
    requestPreview();
  });
  $('undo').addEventListener('click', () => travel(undoStack, redoStack));
  $('redo').addEventListener('click', () => travel(redoStack, undoStack));
  $('save').addEventListener('click', save);
  addEventListener('keydown', (e) => {
    if (!(e.metaKey || e.ctrlKey) || e.target.matches('input, textarea')) return;
    const key = e.key.toLowerCase();
    if (key !== 'z' && key !== 'y') return;
    e.preventDefault();
    if (key === 'y' || e.shiftKey) travel(redoStack, undoStack);
    else travel(undoStack, redoStack);
  });
  addEventListener('beforeunload', (e) => {
    if (server.gm && dirtyFiles().length) e.preventDefault();
  });
}

init().catch((error) => { $('status').textContent = `โหลดหน้าไม่ได้: ${error.message}`; });
