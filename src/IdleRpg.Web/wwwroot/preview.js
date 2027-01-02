// A small screen beside a card that plays what a skill or an item does. One screen for the whole page: the 3D
// board is fetched the first time it is asked for, and drawing stops when the screen closes. Where 3D can not
// be had the same moment is shown in 2D. The fights are real ones, from /api/skill-demo and /api/item-demo.

const WAIT_MS = 500;
const BEFORE_MS = 350;
const AFTER_MS = 450;

const doc = document;
const still = () => matchMedia('(prefers-reduced-motion: reduce)').matches;

let list = null; // what can be played, asked for once
const buttons = new Set();
const demos = new Map();
let screen = null; // the one screen, made when first wanted
let board = null; // the 3D board, or false where there is none
let making = null;
let open = null; // { button, pinned, turn }
let turns = 0;
let waiting = 0;
let frame = 0;

const get = async (url) => {
  const answer = await fetch(url);
  const body = await answer.json();
  if (!answer.ok) throw new Error(body.error ?? `HTTP ${answer.status}`);
  return body;
};

const known = () => (list ??= get('/api/previews').then((l) => ({
  version: l.version, skill: new Set(l.skills), item: new Set(l.items),
})).catch(() => {
  list = null;
  return { version: '', skill: new Set(), item: new Set() };
}));

/**
 * The ▶ for a card: hidden until it is known there is something to play. `weapon` is asked at the moment of
 * opening, so that the screen shows the weapon the build holds then.
 *
 * @param {'skill' | 'item'} kind
 * @param {string} id
 * @param {string} name
 * @param {() => (string | null | undefined)} [weapon]
 * @returns {HTMLButtonElement}
 */
export function previewButton(kind, id, name, weapon = () => null) {
  const button = doc.createElement('button');
  button.type = 'button';
  button.className = 'preview-btn';
  button.textContent = '▶';
  button.hidden = true;
  button.title = `ดูตัวอย่าง ${name}`;
  button.setAttribute('aria-label', button.title);
  button.setAttribute('aria-expanded', 'false');
  Object.assign(button.dataset, { kind, id });
  button.weapon = weapon;
  button.name_ = name;
  known().then((l) => { button.hidden = !l[kind].has(id); });

  button.addEventListener('pointerenter', (e) => {
    if (e.pointerType !== 'mouse') return;
    clearTimeout(waiting);
    waiting = setTimeout(() => show(button, false), WAIT_MS);
  });
  button.addEventListener('pointerleave', (e) => {
    if (e.pointerType !== 'mouse') return;
    clearTimeout(waiting);
    if (open?.button === button && !open.pinned) close();
  });
  button.addEventListener('click', (e) => {
    e.preventDefault();
    e.stopPropagation();
    clearTimeout(waiting);
    if (open?.button === button && open.pinned) close();
    else show(button, true);
  });
  buttons.add(button);
  return button;
}

addEventListener('keydown', (e) => {
  if (e.key !== 'Escape' || !open) return;
  // The window the card is in stays open; only the screen goes.
  e.preventDefault();
  e.stopPropagation();
  close();
}, true);
addEventListener('pointerdown', (e) => {
  if (open && !screen.root.contains(e.target) && e.target !== open.button) close();
}, true);
addEventListener('scroll', () => open && place(), true);
addEventListener('resize', () => open && place());

function make() {
  const root = doc.createElement('div');
  root.className = 'preview';
  root.setAttribute('role', 'dialog');
  const title = doc.createElement('p');
  const view = doc.createElement('div');
  view.className = 'preview-view';
  const box = doc.createElement('div');
  box.className = 'preview-3d';
  const over = doc.createElement('canvas');
  over.className = 'preview-over';
  over.setAttribute('aria-hidden', 'true');
  view.append(box, over);
  const note = doc.createElement('p');
  note.className = 'muted';
  const play = doc.createElement('button');
  play.type = 'button';
  play.textContent = 'เล่น';
  root.append(title, view, note, play);
  return { root, title, view, box, over, note, play };
}

async function theBoard() {
  if (board !== null) return board;
  making ??= (async () => {
    try {
      const module = await import(new URL('play/board.js', doc.baseURI).href);
      return await module.createBoard(screen.box, { lost: () => { board = false; } });
    } catch (error) {
      console.warn('preview 3D:', error.trouble ?? error.message);
      return false;
    }
  })();
  board = await making;
  return board;
}

function place() {
  const at = open.button.getBoundingClientRect();
  const { offsetWidth: w, offsetHeight: h } = screen.root;
  const left = at.right + 8 + w < innerWidth ? at.right + 8 : Math.max(8, at.left - 8 - w);
  screen.root.style.left = `${Math.min(left, innerWidth - w - 8)}px`;
  screen.root.style.top = `${Math.max(8, Math.min(at.top, innerHeight - h - 8))}px`;
}

function close() {
  cancelAnimationFrame(frame);
  clearTimeout(waiting);
  open?.button.setAttribute('aria-expanded', 'false');
  open = null;
  screen?.root.remove();
}

// One fight is asked for once, however often its card is looked at.
function demo(version, kind, id, weapon) {
  const key = [version, kind, id, kind === 'skill' ? weapon : ''].join('|');
  if (!demos.has(key)) {
    const url = kind === 'skill'
      ? `/api/skill-demo/${encodeURIComponent(id)}?weapon=${encodeURIComponent(weapon)}`
      : `/api/item-demo/${encodeURIComponent(id)}`;
    const asked = get(url).then((d) => ({ ...d, source: d.source ?? id }));
    // A skill the weapon in hand can not use is shown with the usual one.
    demos.set(key, kind === 'skill' && weapon !== 'melee' ? asked.catch(() => demo(version, kind, id, 'melee')) : asked);
    demos.get(key).catch(() => demos.delete(key));
  }
  return demos.get(key);
}

async function show(button, pinned) {
  if (open?.button === button) {
    open.pinned ||= pinned;
    return;
  }
  close();
  screen ??= make();
  const turn = ++turns;
  open = { button, pinned, turn };
  button.setAttribute('aria-expanded', 'true');
  screen.title.textContent = button.name_;
  screen.root.setAttribute('aria-label', `ตัวอย่าง ${button.name_}`);
  screen.note.textContent = 'กำลังโหลด…';
  screen.play.hidden = true;
  screen.view.classList.add('empty');
  // Inside a modal window, or the window would cover it.
  (button.closest('dialog') ?? doc.body).append(screen.root);
  place();
  try {
    list = null;
    const { version } = await known();
    if (open?.turn !== turn) return;
    const { kind, id } = button.dataset;
    const shown = await demo(version, kind, id, button.weapon() ?? 'melee');
    if (open?.turn !== turn) return;
    const three = await theBoard();
    if (open?.turn !== turn) return;
    const names = await (theBoard.names ??= get('/api/presets').then((p) => p.skillNames));
    if (three && !(await three.show(shown.replay, names))) return;
    if (open?.turn !== turn) return;
    screen.view.classList.remove('empty');
    screen.note.textContent = '';
    play(shown, three, turn);
  } catch (error) {
    if (open?.turn === turn) screen.note.textContent = error.message;
  }
}

// The tiles the skill or item reached at its moment: its own, those the weapon added, and whom it hit.
function struck(shown) {
  const { events } = shown.replay;
  const at = new Map();
  const cells = new Map();
  const add = (c) => c && cells.set(`${c.col},${c.row}`, c);
  for (const e of events) {
    if (e.t > shown.atMs + 400) break;
    if (e.type === 'spawn') at.set(e.unitId, e.cell);
    else if (e.to) at.set(e.unitId, e.to);
    if (e.t < shown.atMs) continue;
    const own = (e.skillId ?? e.sourceId) === shown.source && e.unitId === shown.casterId;
    if (!own) continue;
    for (const c of e.cells ?? []) add(c);
    if (e.targetId && e.targetId !== e.unitId) add(at.get(e.targetId));
  }
  return [...cells.values()];
}

function play(shown, three, turn) {
  const cells = struck(shown);
  let start = shown.atMs - BEFORE_MS;
  let end = shown.atMs + 900;
  if (three) {
    const scenes = three.scenesOf(shown.source)
      .filter((s) => s.unitId === shown.casterId && s.impact >= shown.atMs && s.impact < shown.atMs + 500);
    start = Math.min(shown.atMs, ...scenes.map((s) => s.start)) - BEFORE_MS;
    end = Math.max(end - AFTER_MS, ...scenes.map((s) => s.end)) + AFTER_MS;
  }
  const draw = (t) => {
    if (three) three.draw(t);
    outline(shown, three, cells, t);
  };
  const run = () => {
    let from = performance.now();
    const step = (now) => {
      if (open?.turn !== turn) return;
      if (now - from > end - start) from = now;
      draw(start + (now - from));
      frame = requestAnimationFrame(step);
    };
    frame = requestAnimationFrame(step);
  };
  if (still()) {
    draw(shown.atMs + 60);
    screen.play.hidden = false;
    screen.play.onclick = () => {
      screen.play.hidden = true;
      run();
    };
  } else run();
}

// Outlines of the reached tiles, over the 3D picture; or, without 3D, the whole moment drawn flat.
function outline(shown, three, cells, t) {
  const { over } = screen;
  const ratio = devicePixelRatio || 1;
  const w = over.clientWidth;
  const h = over.clientHeight;
  if (over.width !== Math.round(w * ratio)) {
    over.width = Math.round(w * ratio);
    over.height = Math.round(h * ratio);
  }
  const ctx = over.getContext('2d');
  ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
  ctx.clearRect(0, 0, w, h);
  const { board: size, events } = shown.replay;
  const theme = getComputedStyle(doc.documentElement);
  const colour = (name) => theme.getPropertyValue(`--${name}`).trim();
  const ring = (points) => {
    ctx.beginPath();
    points.forEach((p, i) => (i ? ctx.lineTo(p.x, p.y) : ctx.moveTo(p.x, p.y)));
    ctx.closePath();
  };
  ctx.strokeStyle = colour('crit');
  ctx.lineWidth = 2;
  if (three) {
    if (t < shown.atMs) return;
    const corners = three.cells();
    for (const c of cells) {
      // Seven points a cell: its middle, then its corners out of order.
      const first = (c.row * size.cols + c.col) * 7;
      ring([1, 3, 4, 2, 6, 5].map((i) => corners[first + i]));
      ctx.stroke();
    }
    return;
  }

  const r = Math.min(w / ((size.cols + 0.5) * Math.sqrt(3)), h / (size.rows * 1.5 + 0.5));
  const centre = (c) => ({
    x: r * Math.sqrt(3) * (c.col + 0.5 * (c.row & 1) + 0.5), y: r * (1.5 * (size.rows - 1 - c.row) + 1),
  });
  const hex = (c, scale) => {
    const o = centre(c);
    ring(Array.from({ length: 6 }, (_, i) => ({
      x: o.x + r * scale * Math.cos(Math.PI / 3 * i - Math.PI / 2), y: o.y + r * scale * Math.sin(Math.PI / 3 * i - Math.PI / 2),
    })));
  };
  for (let row = 0; row < size.rows; row++) {
    for (let col = 0; col < size.cols; col++) {
      hex({ col, row }, 0.95);
      ctx.fillStyle = colour(row < size.rows / 2 ? 'board-own' : 'board-foe');
      ctx.fill();
    }
  }
  if (t >= shown.atMs) {
    for (const c of cells) {
      hex(c, 0.95);
      ctx.stroke();
    }
  }
  const units = new Map();
  for (const e of events) {
    if (e.t > Math.max(0, t)) break;
    if (e.type === 'spawn') units.set(e.unitId, { side: e.side, cell: e.cell });
    else if (e.to && units.has(e.unitId)) units.get(e.unitId).cell = e.to;
    else if (e.type === 'death') units.delete(e.unitId);
  }
  for (const [id, unit] of units) {
    const o = centre(unit.cell);
    ctx.beginPath();
    ctx.arc(o.x, o.y, r * 0.5, 0, Math.PI * 2);
    ctx.fillStyle = colour(unit.side === 'player' ? 'accent' : 'hp-low');
    ctx.fill();
    if (id === shown.casterId) {
      ctx.strokeStyle = colour('ink');
      ctx.stroke();
      ctx.strokeStyle = colour('crit');
    }
  }
}
