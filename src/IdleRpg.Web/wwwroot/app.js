import { advance, emptyState, stateAt } from './replay.js';

const $ = (id) => document.getElementById(id);
const canvas = $('board');
const ctx = canvas.getContext('2d');

const HEX = 38; // centre to corner
const W = Math.sqrt(3) * HEX;
const FLASH_MS = 600;
const SHARPNESS = 2; // canvas pixels per drawn unit, so the scaled-up board stays crisp

const STATUS = {
  stun: 'มึน', knockdown: 'ล้ม', hold: 'ตรึง', sleep: 'หลับ', daze: 'เหม่อ', dance: 'เต้น', blind: 'บอด',
  slow: 'ช้า', taunt: 'ยั่ว', stealth: 'ซ่อน', poison: 'พิษ', bleed: 'เลือด', burn: 'ไหม้',
  phantasm: 'หลอน', curse: 'สาป', deathMark: 'หมาย', exposed: 'เปิด',
};
const REASON = {
  mp: 'MP ไม่พอ', condition: 'เงื่อนไขไม่เข้า', cooldown: 'ติด cooldown', notReached: 'ไม่เคยถึงคิวใช้',
};

let board = { cols: 7, rows: 8, playerRows: 4 };
let custom = null; // a build sent over from the editor
let skillNames = {};
let companions = [];
let fight = null;
let state = emptyState();
let time = 0;
let playing = false;
let speed = 1;
let previous = 0;

const skillName = (id) =>
  ({ basic: 'โจมตีปกติ', freeAttack: 'Free Attack', empowered: 'Empowered' })[id] ?? skillNames[id] ?? id;
const seconds = (ms) => (ms / 1000).toFixed(1);

// Odd rows sit half a hex to the right; the player's rows are drawn at the bottom.
function centre(cell) {
  return {
    x: W * (cell.col + 0.5 * (cell.row & 1)) + W / 2 + 8,
    y: HEX * 1.5 * (board.rows - 1 - cell.row) + HEX + 8,
  };
}

function position(unit, t) {
  const to = centre(unit.cell);
  if (!unit.move || unit.move.ms <= 0 || t >= unit.move.start + unit.move.ms) return to;
  const from = centre(unit.move.from);
  const k = (t - unit.move.start) / unit.move.ms;
  return { x: from.x + (to.x - from.x) * k, y: from.y + (to.y - from.y) * k };
}

function hexPath(x, y, size) {
  ctx.beginPath();
  for (let i = 0; i < 6; i++) {
    const a = (Math.PI / 180) * (60 * i - 30);
    ctx.lineTo(x + size * Math.cos(a), y + size * Math.sin(a));
  }
  ctx.closePath();
}

function paintCells(cells, fill, stroke, dashed) {
  for (const cell of cells) {
    const { x, y } = centre(cell);
    hexPath(x, y, HEX - 3);
    ctx.fillStyle = fill;
    ctx.fill();
    if (stroke) {
      ctx.setLineDash(dashed ? [6, 4] : []);
      ctx.strokeStyle = stroke;
      ctx.lineWidth = 2;
      ctx.stroke();
      ctx.setLineDash([]);
    }
  }
}

function text(value, x, y, size, color) {
  ctx.font = `bold ${size}px system-ui, sans-serif`;
  ctx.textAlign = 'center';
  ctx.textBaseline = 'middle';
  ctx.lineWidth = 3;
  ctx.strokeStyle = '#000a';
  ctx.strokeText(value, x, y);
  ctx.fillStyle = color;
  ctx.fillText(value, x, y);
}

function bar(x, y, width, part, color) {
  ctx.fillStyle = '#000a';
  ctx.fillRect(x - width / 2, y, width, 4);
  ctx.fillStyle = color;
  ctx.fillRect(x - width / 2, y, width * Math.max(0, Math.min(1, part)), 4);
}

function drawUnit(unit) {
  const { x, y } = position(unit, time);
  const boss = unit.name === 'brute';
  const r = boss ? 22 : 16;
  const companion = unit.side === 'player' && companions.includes(unit.name);
  ctx.fillStyle = companion ? '#12b886' : unit.side === 'player' ? '#4c6ef5' : boss ? '#ae3ec9' : '#e8590c';
  ctx.beginPath();
  if (unit.side === 'player') {
    ctx.arc(x, y, r, 0, Math.PI * 2);
  } else if (boss) {
    hexPath(x, y, r);
  } else {
    ctx.rect(x - r + 3, y - r + 3, (r - 3) * 2, (r - 3) * 2);
  }
  ctx.fill();
  text(unit.side === 'player' ? unit.name[0].toUpperCase() : unit.name[0], x, y, 14, '#fff');

  const width = 40;
  bar(x, y - r - 9, width, unit.hp / unit.maxHp, unit.side === 'player' ? '#51cf66' : '#ff6b6b');
  if (unit.shield > 0) {
    ctx.fillStyle = '#e9ecef';
    ctx.fillRect(x - width / 2, y - r - 12, width * Math.min(1, unit.shield / unit.maxHp), 3);
  }
  if (unit.maxMp > 0) bar(x, y - r - 4, width, unit.mp / unit.maxMp, '#339af0');

  let i = 0;
  for (const [status, stacks] of unit.statuses) {
    const label = (STATUS[status] ?? status) + (stacks > 1 ? stacks : '');
    text(label, x, y + r + 7 + i++ * 11, 10, '#ffd43b');
  }
}

function draw() {
  ctx.clearRect(0, 0, canvas.width / SHARPNESS, canvas.height / SHARPNESS);
  for (let row = 0; row < board.rows; row++) {
    for (let col = 0; col < board.cols; col++) {
      const { x, y } = centre({ col, row });
      hexPath(x, y, HEX - 1);
      ctx.fillStyle = row < board.playerRows ? '#131d2e' : '#2a161d';
      ctx.fill();
      ctx.strokeStyle = '#2d303d';
      ctx.lineWidth = 1;
      ctx.stroke();
    }
  }
  if (!fight) return;

  for (const area of state.areas.values()) paintCells(area.cells, '#e8590c55', '#e8590c');

  // Skill areas that just went off, then warnings for casts still in progress (e.g. Slam).
  const recent = fight.events.filter((e) => e.t <= time && e.t > time - FLASH_MS);
  for (const e of recent.filter((e) => e.type === 'cast')) {
    const side = state.units.get(e.unitId)?.side;
    paintCells(e.cells, side === 'player' ? '#74c0fc44' : '#ff6b6b55');
  }
  for (const cast of state.casts.values()) {
    const progress = Math.min(1, (time - cast.start) / cast.ms);
    paintCells(cast.cells, `rgba(250, 82, 82, ${0.15 + 0.35 * progress})`, '#ffd43b', true);
  }

  const living = [...state.units.values()].filter((u) => !u.dead);
  living.forEach(drawUnit);

  for (const cast of state.casts.values()) {
    if (cast.cells.length) {
      const { x, y } = centre(cast.cells[0]);
      text(`⚠ ${skillName(cast.skillId)}`, x, y - 24, 13, '#ffd43b');
    }
  }

  const stacked = new Map();
  for (const e of recent) {
    const age = (time - e.t) / FLASH_MS;
    const unit = state.units.get(e.type === 'cast' ? e.unitId : e.targetId);
    if (!unit) continue;
    const { x, y } = position(unit, time);
    const n = stacked.get(unit.id) ?? 0;
    const rise = 18 * age + n * 12;
    if (e.type === 'damage') {
      text(e.crit ? `${e.amount}!` : `${e.amount}`, x + 14, y - 14 - rise, e.crit ? 17 : 13, e.crit ? '#ffd43b' : '#fff');
    } else if (e.type === 'heal') {
      text(`+${e.amount}`, x - 14, y - 14 - rise, 13, '#8ce99a');
    } else if (e.type === 'miss') {
      text('พลาด', x + 14, y - 14 - rise, 12, '#adb5bd');
    } else if (e.type === 'cast') {
      text(skillName(e.skillId), x, y - 36, 13, '#a5d8ff');
      continue;
    } else {
      continue;
    }
    stacked.set(unit.id, n + 1);
  }
}

function describe(e) {
  const who = (id) => {
    const u = state.units.get(id);
    return u ? `${u.name} #${id}` : `#${id}`;
  };
  switch (e.type) {
    case 'cast': return `${who(e.unitId)} ใช้ ${skillName(e.skillId)}`;
    case 'castStart': return `${who(e.unitId)} กำลังร่าย ${skillName(e.skillId)}`;
    case 'castInterrupted': return `${skillName(e.skillId)} ของ ${who(e.unitId)} ถูกยกเลิก`;
    case 'gaugeUse': return `${who(e.unitId)} ใช้ ${skillName(e.useId)}`;
    case 'statusApply': return `${who(e.targetId)} ติด ${STATUS[e.status] ?? e.status}`;
    case 'spawn': return e.t > 0 && companions.includes(e.name) ? `${e.name} #${e.unitId} กลับมา` : null;
    case 'death': return `${who(e.unitId)} ตาย`;
    case 'wave': return `ระลอกใหม่ ${e.count} ตัว`;
    case 'end': return e.outcome === 'victory' ? 'ชนะ' : e.reason === 'timeout' ? 'แพ้ (หมดเวลา)' : 'แพ้';
    default: return null;
  }
}

function showLog() {
  const lines = [];
  for (let i = state.index - 1; i >= 0 && lines.length < 8; i--) {
    const e = fight.events[i];
    const line = describe(e);
    if (line) lines.push({ t: e.t, type: e.type, line });
  }
  $('log').replaceChildren(...lines.map(({ t, type, line }) => {
    const item = Object.assign(document.createElement('li'), { className: type });
    item.append(Object.assign(document.createElement('time'), { textContent: `${seconds(t)}s` }), line);
    return item;
  }));
}

function table(title, head, rows) {
  const element = (tag, value) => Object.assign(document.createElement(tag), { textContent: value });
  const result = document.createElement('div');
  result.append(element('h2', title));
  if (!rows.length) {
    result.append(element('p', 'ไม่มี'));
    return result;
  }
  const t = document.createElement('table');
  for (const [tag, cells] of [['th', head], ...rows.map((r) => ['td', r])]) {
    const tr = document.createElement('tr');
    tr.append(...cells.map((c) => element(tag, c)));
    t.append(tr);
  }
  result.append(t);
  return result;
}

function showSummary() {
  const s = fight.summary;
  const outcome = fight.outcome === 'victory' ? 'ชนะ' : fight.reason === 'timeout' ? 'แพ้ (หมดเวลา)' : 'แพ้';
  const total = s.dealt.reduce((sum, d) => sum + d.damage, 0);

  const end = stateAt(fight.events, fight.durationMs);
  const all = [...end.units.values()];
  const hero = all.find((u) => u.side === 'player' && !companions.includes(u.name));
  const enemies = all.filter((u) => u.side !== 'player');
  const left = hero ? Math.round((Math.max(0, hero.dead ? 0 : hero.hp) * 100) / hero.maxHp) : 0;
  $('result').className = fight.outcome === 'victory' ? '' : 'lost';
  $('result').replaceChildren(
    Object.assign(document.createElement('b'), { textContent: `ผล: ${outcome} ใน ${seconds(fight.durationMs)} วิ` }),
    Object.assign(document.createElement('div'), {
      textContent: `HP เหลือ ${left}% · กำจัดศัตรู ${enemies.filter((u) => u.dead).length}/${enemies.length} ตัว`,
    }));

  $('dealt').replaceChildren(table('ดาเมจที่ทำ', ['ที่มา', 'ใช้', 'โดน', 'ดาเมจ', '%'], s.dealt.map((d) =>
    // A gauge use such as Empowered hits nothing by itself.
    d.hits ? [skillName(d.source), d.uses, d.hits, d.damage, total ? Math.round((d.damage * 100) / total) : 0]
      : [skillName(d.source), d.uses, '-', '-', '-'])));
  $('taken').replaceChildren(
    table('ดาเมจที่รับ', ['ต้นเหตุ', 'โดน', 'ดาเมจ', 'โล่รับ'], s.taken.map((d) =>
      [`${d.attacker}: ${skillName(d.source)}`, d.hits, d.damage, d.absorbed])),
    table('สาเหตุที่ตาย', ['ตัวละคร', 'เวลา', 'โดนอะไร', 'ดาเมจ'], s.deaths.map((d) =>
      [d.name, seconds(d.t), d.attacker ? `${d.attacker}: ${skillName(d.source)}` : '-', d.amount])));
  $('unused').replaceChildren(
    table('สกิลที่ไม่เคยใช้', ['สกิล', 'เหตุผล'], s.unused.map((u) => [skillName(u.skill), REASON[u.reason]])));
}

function openPanel(name) {
  for (const b of $('panels').children) b.classList.toggle('on', b.dataset.panel === name);
  for (const p of document.querySelectorAll('.panel')) p.hidden = p.id !== name;
}

function refresh() {
  draw();
  if (!fight) return;
  $('seek').value = time;
  $('clock').textContent = `${seconds(time)} / ${seconds(fight.durationMs)} วิ`;
  $('play').textContent = playing ? 'หยุด' : 'เล่น';
  showLog();
  // The result and its tables stay closed until the replay reaches the end.
  const done = time >= fight.durationMs;
  $('result').hidden = !done;
  for (const b of $('panels').children) b.disabled = !done && b.dataset.panel !== 'log';
  if (!done) openPanel('log');
}

function seek(t) {
  time = Math.max(0, Math.min(fight.durationMs, t));
  state = stateAt(fight.events, time);
  refresh();
}

function frame(now) {
  if (playing) {
    time = Math.min(fight.durationMs, time + (now - previous) * speed);
    advance(state, fight.events, time);
    if (time >= fight.durationMs) playing = false;
    refresh();
  }
  previous = now;
  requestAnimationFrame(frame);
}

async function json(url, options) {
  const response = await fetch(url, options);
  const body = await response.json();
  if (!response.ok) throw new Error(body.error ?? response.statusText);
  return body;
}

async function start(event) {
  event.preventDefault();
  $('error').textContent = '';
  try {
    fight = await json('/api/battle', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        build: $('build').value, custom: $('build').value === '__custom' ? custom : null, stage: Number($('stage').value),
        preset: $('preset').value, seed: Number($('seed').value),
      }),
    });
  } catch (error) {
    $('error').textContent = `เริ่มไฟต์ไม่ได้: ${error.message}`;
    return;
  }
  board = fight.board;
  $('caption').textContent = `ด่าน ${$('stage').value} · seed ${$('seed').value} · สนาม ${board.cols}×${board.rows}`;
  openPanel('log');
  $('seek').max = fight.durationMs;
  $('seek').disabled = $('play').disabled = false;
  showSummary();
  playing = true;
  seek(0);
}

async function init() {
  const [presets, builds] = await Promise.all([json('/api/presets'), json('/api/test-builds')]);
  skillNames = presets.skillNames;
  companions = presets.companions;
  $('preset').replaceChildren(...presets.presets.map((p) => new Option(`${p.id} (${p.count} ตัว)`, p.id)));
  $('build').replaceChildren(...builds.map((b) => new Option(
    `${b.id}: ${b.skills.map((s) => `${skillName(s.id)} Lv${s.level}`).join(', ')}${b.companion ? ` + ${b.companion}` : ''}`, b.id)));

  canvas.width = (Math.ceil(W * (board.cols + 0.5)) + 16) * SHARPNESS;
  canvas.height = (Math.ceil(HEX * (1.5 * board.rows + 0.5)) + 16) * SHARPNESS;
  ctx.scale(SHARPNESS, SHARPNESS);

  $('setup').addEventListener('submit', start);
  $('panels').addEventListener('click', (e) => {
    if (e.target.dataset.panel) openPanel(e.target.dataset.panel);
  });
  $('play').addEventListener('click', () => {
    if (!playing && time >= fight.durationMs) seek(0);
    playing = !playing;
    refresh();
  });
  $('seek').addEventListener('input', () => seek(Number($('seek').value)));
  $('speeds').addEventListener('click', (e) => {
    if (!e.target.dataset.speed) return;
    speed = Number(e.target.dataset.speed);
    for (const b of $('speeds').children) b.classList.toggle('on', b === e.target);
  });
  draw();
  requestAnimationFrame(frame);

  const sent = location.hash === '#custom' && JSON.parse(sessionStorage.getItem('fight') ?? 'null');
  if (sent) {
    custom = sent.custom;
    $('build').prepend(new Option(`build ของฉัน: ${custom.name}`, '__custom'));
    $('build').value = '__custom';
    $('stage').value = sent.stage;
    $('preset').value = sent.preset;
    $('seed').value = sent.seed;
    $('setup').requestSubmit();
  }
}

init().catch((error) => { $('error').textContent = `โหลดหน้าไม่ได้: ${error.message}`; });
