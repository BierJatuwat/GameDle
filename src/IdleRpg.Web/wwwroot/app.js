import { offer, shared } from './team.js';
import { advance, emptyState, stateAt } from './replay.js';
import { namer } from './names.js';
import { marksOf } from './marks.js';
import { itemOf, itemsAtWork } from './item-calls.js';
import { ReplayClock } from './replay-clock.js';
import { View3d } from './view3d.js';
import { enemyPath } from './enemies.js';
import { enemyLook, goneFrom, groupHint, loadLooks, looks } from './looks.js';

const $ = (id) => document.getElementById(id);
const canvas = $('board');
const ctx = canvas.getContext('2d');

const HEX = 38; // centre to corner
const W = Math.sqrt(3) * HEX;
const FLASH_MS = 600;
const ARROW_MS = 250;
const SHARPNESS = 2; // canvas pixels per drawn unit, so the scaled-up board stays crisp

const STATUS = {
  stun: 'มึน', knockdown: 'ล้ม', hold: 'ตรึง', sleep: 'หลับ', daze: 'เหม่อ', dance: 'เต้น', blind: 'บอด',
  slow: 'ช้า', taunt: 'ยั่ว', stealth: 'ซ่อน', poison: 'พิษ', bleed: 'เลือด', burn: 'ไหม้',
  phantasm: 'หลอน', curse: 'สาป', deathMark: 'หมาย', exposed: 'เปิด',
};
const REASON = {
  condition: 'เงื่อนไขไม่เข้า', cooldown: 'ติด cooldown', notReached: 'ไม่เคยถึงคิวใช้',
};

let board = { cols: 7, rows: 8, playerRows: 4 };
let custom = null; // a build sent over from the editor
let tried = null; // an item not in the game, worn by that build for one look
let skillNames = {};
let companions = [];
let presets = [];
let fight = null;
let state = emptyState();
let time = 0; // of the fight: what the clock shows
let previous = 0;
const clock = new ReplayClock();

const asked = new URLSearchParams(location.search);
const VIEW = 'replay-view';
/** How long a new fight waits for the 3D board before it starts in 2D. */
const WAIT_MS = 3000;
/** The small window is drawn no oftener than this. */
const MINI_FRAME_MS = 1000 / 30 - 2;
let wanted = firstView(); // what the player chose, whatever can be shown
let waiting = 0; // until when a new fight holds still for the 3D board
const view = new View3d($('board3d'), viewChanged);

// What `unitId` calls it; without one, what the party does.
const skillName = (id, unitId) => namer(fight, skillNames)(id, unitId);
// What skills left on units that the log has no event of, worked out once for each fight.
const marked = new WeakMap();
const marks = () => {
  if (!marked.has(fight)) marked.set(fight, marksOf(fight.events, fight.looks));
  return marked.get(fight);
};
const seconds = (ms) => (ms / 1000).toFixed(1);
const MONO = '"IBM Plex Mono", ui-monospace, monospace';
const THAI = '"Noto Sans Thai", system-ui, sans-serif';
const icon = (name) => Object.assign(document.createElement('span'), { className: 'icon', textContent: name, ariaHidden: 'true' });
const el = (tag, props = {}, ...children) => {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children);
  return node;
};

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
  // A blink is not travelled: the unit is gone from one cell and then at the other.
  if (unit.move.style === 'blink') return k < 0.5 ? from : to;
  const lift = unit.move.style === 'leap' ? Math.sin(Math.PI * k) * HEX * 2 : 0;
  return { x: from.x + (to.x - from.x) * k, y: from.y + (to.y - from.y) * k - lift };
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

// The board is painted in the colours of the page, looked up once in style.css.
const paints = new Map();
function paint(name) {
  if (!paints.has(name)) paints.set(name, getComputedStyle(document.documentElement).getPropertyValue(`--${name}`).trim());
  return paints.get(name);
}

function text(value, x, y, size, color, family = MONO) {
  ctx.font = `bold ${size}px ${family}, ${THAI}`;
  ctx.textAlign = 'center';
  ctx.textBaseline = 'middle';
  ctx.lineWidth = 3;
  ctx.strokeStyle = paint('board-outline');
  ctx.strokeText(value, x, y);
  ctx.fillStyle = color;
  ctx.fillText(value, x, y);
}

function bar(x, y, width, part, color, height) {
  ctx.fillStyle = paint('board-ground');
  ctx.fillRect(x - width / 2, y, width, height);
  ctx.fillStyle = color;
  ctx.fillRect(x - width / 2, y, width * Math.max(0, Math.min(1, part)), height);
}

function drawUnit(unit) {
  const { x, y } = position(unit, time);
  const enemy = unit.side === 'player' ? null : enemyLook(unit.name);
  const r = enemy?.boss ? 22 : 16;
  const companion = unit.side === 'player' && companions.includes(unit.name);
  // A companion may have colours of its own; without them it takes the page's.
  const pet = companion ? looks.companions[unit.name] : null;
  const [fill, stroke] = enemy ? [enemy.fill, enemy.stroke]
    : companion ? [pet?.fill ?? paint('pet'), pet?.stroke ?? paint('pet-line')] : [paint('own'), paint('own-line')];
  if (enemy) {
    enemyPath(ctx, enemy.shape, x, y, enemy.boss ? r : r - 2);
  } else {
    ctx.beginPath();
    ctx.arc(x, y, r, 0, Math.PI * 2);
  }
  ctx.fillStyle = fill;
  ctx.fill();
  ctx.strokeStyle = stroke;
  ctx.lineWidth = 2;
  ctx.stroke();
  text(pet?.short ?? unit.name[0].toUpperCase(), x, y, 14, paint('board-mark'));

  const width = 34;
  bar(x, y - r - 10, width, unit.hp / unit.maxHp, unit.hp * 100 > unit.maxHp * 35 ? paint('hp') : paint('hp-low'), 5);
  if (unit.shield > 0) {
    ctx.fillStyle = paint('shield');
    ctx.fillRect(x - width / 2, y - r - 14, width * Math.min(1, unit.shield / unit.maxHp), 3);
  }

  let i = 0;
  for (const [status, stacks] of unit.statuses) {
    const label = (STATUS[status] ?? status) + (stacks > 1 ? stacks : '');
    text(label, x, y + r + 8 + i++ * 12, 11, paint('crit'), THAI);
  }
  for (const mark of marks()) {
    if (mark.targetId !== unit.id || mark.count === 0 || time < mark.from || time >= mark.until) continue;
    const label = skillName(mark.skillId, mark.unitId) + (mark.growing ? ` ×${mark.count}` : '');
    text(label, x, y + r + 8 + i++ * 12, 11, paint('crit'), THAI);
  }
}

// Who shoots arrows: the player's own character holding a weapon that does, and the enemies said to.
const shoots = (unit) => unit?.side === 'player'
  ? !!looks.weapons[fight.weapon]?.arrows && !companions.includes(unit.name)
  : !!looks.enemies[unit?.name]?.arrows;

// An arrow for each attack of an archer: a plain attack, a hit that lands as its skill is used,
// or a shot fired back.
function drawArrows(recent) {
  const used = new Set(recent.filter((e) => e.type === 'cast').map((e) => `${e.unitId}@${e.t}`));
  // An item's shot flies too, but not the fire of a ring worn by an archer.
  const sent = new Set(recent.filter((e) => e.type === 'autoCast' && fight.looks?.[e.skillId]?.kind.includes('weapon'))
    .map((e) => `${e.unitId}@${e.t}@${e.skillId}`));
  const flies = (e) => (e.sourceId?.includes('/') ? sent.has(`${e.unitId}@${e.t}@${e.sourceId}`)
    : used.has(`${e.unitId}@${e.t}`) || fight.counters?.includes(e.sourceId));
  for (const e of recent) {
    if (e.type !== 'basicAttack'
      && !(e.type === 'damage' && flies(e))) continue;
    const from = state.units.get(e.unitId);
    const to = state.units.get(e.targetId);
    const k = (time - e.t) / ARROW_MS;
    if (!shoots(from) || !to || k > 1) continue;
    const a = position(from, e.t);
    const b = position(to, e.t);
    const angle = Math.atan2(b.y - a.y, b.x - a.x);
    const tip = { x: a.x + (b.x - a.x) * k, y: a.y + (b.y - a.y) * k };
    ctx.save();
    ctx.translate(tip.x, tip.y);
    ctx.rotate(angle);
    ctx.strokeStyle = paint('arrow');
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.moveTo(-18, 0);
    ctx.lineTo(0, 0);
    ctx.moveTo(-6, -4);
    ctx.lineTo(0, 0);
    ctx.lineTo(-6, 4);
    ctx.stroke();
    ctx.restore();
  }
}

function drawMove(e) {
  const from = centre(e.from);
  const to = centre(e.to);
  const age = (time - e.t) / FLASH_MS;
  ctx.save();
  ctx.globalAlpha = Math.max(0, 1 - age);
  // A jump by an enemy is an attack on the back line: drawn in red.
  ctx.strokeStyle = e.style === 'blink' ? paint('blink')
    : state.units.get(e.unitId)?.side === 'enemy' ? paint('hp-low') : paint('moved');
  ctx.lineWidth = e.style === 'dash' ? 8 : 3;
  if (e.style === 'blink') {
    for (const at of [from, to]) {
      ctx.beginPath();
      ctx.arc(at.x, at.y, HEX * (0.4 + 0.5 * age), 0, Math.PI * 2);
      ctx.stroke();
    }
  } else {
    ctx.setLineDash(e.style === 'roll' ? [5, 5] : e.style === 'pull' ? [10, 4] : []);
    ctx.beginPath();
    ctx.moveTo(from.x, from.y);
    if (e.style === 'leap') ctx.quadraticCurveTo((from.x + to.x) / 2, Math.min(from.y, to.y) - HEX * 3, to.x, to.y);
    else ctx.lineTo(to.x, to.y);
    ctx.stroke();
  }
  ctx.restore();
}

// A beam from whoever healed to whoever was healed.
function drawHeals(recent) {
  for (const e of recent) {
    if (e.type !== 'heal' || !looks.friendlySkills.includes(e.sourceId)) continue;
    const from = state.units.get(e.unitId);
    const to = state.units.get(e.targetId);
    if (!from || !to) continue;
    const a = position(from, time);
    const b = position(to, time);
    ctx.save();
    ctx.globalAlpha = Math.max(0, 1 - (time - e.t) / FLASH_MS);
    ctx.strokeStyle = paint('mend');
    ctx.lineWidth = 4;
    ctx.beginPath();
    ctx.moveTo(a.x, a.y);
    ctx.lineTo(b.x, b.y);
    ctx.stroke();
    ctx.beginPath();
    ctx.arc(b.x, b.y, 22, 0, Math.PI * 2);
    ctx.stroke();
    ctx.restore();
  }
}

function draw() {
  ctx.clearRect(0, 0, canvas.width / SHARPNESS, canvas.height / SHARPNESS);
  for (let row = 0; row < board.rows; row++) {
    for (let col = 0; col < board.cols; col++) {
      const { x, y } = centre({ col, row });
      hexPath(x, y, HEX - 1);
      ctx.fillStyle = row < board.playerRows ? paint('board-own') : paint('board-foe');
      ctx.fill();
      ctx.strokeStyle = paint('board-line');
      ctx.lineWidth = 1;
      ctx.stroke();
    }
  }
  if (!fight) return;

  for (const area of state.areas.values()) {
    // An enemy's area hurts: red, dashed. The player's own is blue.
    if (area.side === 'player') paintCells(area.cells, paint('area-own'), paint('area-own-line'));
    else paintCells(area.cells, paint('area-foe'), paint('area-foe-line'), true);
  }

  // Skill areas that just went off, then warnings for casts still in progress (e.g. Slam).
  const recent = fight.events.filter((e) => e.t <= time && e.t > time - FLASH_MS);
  for (const e of recent.filter((e) => e.type === 'cast' || e.type === 'autoCast')) {
    const side = state.units.get(e.unitId)?.side;
    paintCells(e.cells, side === 'player' ? paint('lit-own') : looks.friendlySkills.includes(e.skillId) ? paint('lit-help') : paint('lit-foe'));
  }
  // The tiles the weapon added to a skill, outlined apart from the skill's own.
  for (const e of recent.filter((e) => e.type === 'weaponReach')) paintCells(e.cells, paint('lit-own'), paint('crit'), true);
  for (const cast of state.casts.values()) {
    const progress = Math.min(1, (time - cast.start) / cast.ms);
    const colour = looks.friendlySkills.includes(cast.skillId) ? paint('cast-help') : paint('cast-foe');
    paintCells(cast.cells, `rgba(${colour}, ${0.15 + 0.35 * progress})`, paint('crit'), true);
  }

  // Where a mobility skill or a jump moved someone: a trail, or two rings for a blink.
  for (const e of recent.filter((e) => e.type === 'mobility')) drawMove(e);
  for (const e of recent.filter((e) => e.type === 'jump')) drawMove({ ...e, style: 'leap' });

  const living = [...state.units.values()].filter((u) => !u.dead);
  living.forEach(drawUnit);
  drawArrows(recent);
  drawHeals(recent);

  // How long each enemy area has left, over the units so it stays readable.
  for (const area of state.areas.values()) {
    if (area.side === 'player' || !area.cells.length || area.end <= time) continue;
    const { x, y } = centre(area.cells[0]);
    text(`⚠ ${seconds(area.end - time)}`, x, y + HEX * 0.55, 12, paint('area-foe-line'));
  }

  for (const [unitId, cast] of state.casts) {
    if (cast.cells.length) {
      const { x, y } = centre(cast.cells[0]);
      text(`⚠ ${skillName(cast.skillId, unitId)}`, x, y - 24, 13, paint('crit'));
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
      text(e.crit ? `${e.amount}!` : `${e.amount}`, x + 14, y - 14 - rise, e.crit ? 17 : 13, e.crit ? paint('crit') : paint('board-mark'));
    } else if (e.type === 'heal') {
      text(`+${e.amount}`, x - 14, y - 14 - rise, 13, paint('mend'));
    } else if (e.type === 'miss') {
      text('พลาด', x + 14, y - 14 - rise, 12, paint('missed'));
    } else if (e.type === 'cast') {
      text(skillName(e.skillId, e.unitId), x, y - 36, 13, paint('skill'));
      continue;
    } else {
      continue;
    }
    stacked.set(unit.id, n + 1);
  }

  // The items at work, one line each over the name of a skill.
  for (const { unitId, items } of itemsAtWork(recent, fight)) {
    const unit = state.units.get(unitId);
    if (!unit) continue;
    const { x, y } = position(unit, time);
    const named = recent.some((e) => e.type === 'cast' && e.unitId === unitId) ? 1 : 0;
    items.forEach(({ item }, i) => text(skillName(item, unitId), x, y - 36 - (i + named) * 14, 12, paint('item'), THAI));
  }
}

// "<item> sends out <skill>", or for a skill that goes out again, whose it is and what makes it.
function sent(e, who) {
  const item = itemOf(e, fight);
  const [, skill] = e.skillId.split('/');
  const from = item ? [skillName(item, e.unitId), 'item'] : who(e.unitId);
  if (e.reason === 'copy') return [from, ' ปล่อย ', [skillName(skill ?? e.skillId, e.unitId), 'skill'], ' ซ้ำ'];
  return skill ? [from, ' ปล่อย ', [skillName(skill, e.unitId), 'skill']] : [from, ` ทำงานใส่ ${who(e.targetId)}`];
}

// A log line is a list of plain strings and [text, colour class] pairs.
function describe(e) {
  const who = (id) => {
    const u = state.units.get(id);
    return u ? `${u.name} #${id}` : `#${id}`;
  };
  const mine = (id) => state.units.get(id)?.side === 'player';
  const skill = (id) => [skillName(id, e.unitId), 'skill'];
  switch (e.type) {
    case 'offHandAttack': return [`${who(e.unitId)} ตีตามด้วยอาวุธมือรอง`];
    case 'cast': return [`${who(e.unitId)} ใช้ `, skill(e.skillId)];
    case 'autoCast': return sent(e, who);
    case 'mobility': return [`${who(e.unitId)} ย้ายช่องด้วย `, skill(e.skillId)];
    case 'jump': return [`${who(e.unitId)} กระโดด`];
    case 'castStart': return [`⚠ ${who(e.unitId)} กำลังร่าย ${skillName(e.skillId, e.unitId)}`];
    case 'castInterrupted': return [skill(e.skillId), ` ของ ${who(e.unitId)} ถูกยกเลิก`];
    case 'gaugeUse': return [`${who(e.unitId)} ใช้ `, skill(e.useId)];
    case 'damage': return [[`${who(e.unitId)} → ${who(e.targetId)} ${e.amount}${e.crit ? '! (คริ)' : ''} · ${skillName(e.sourceId, e.unitId)}`,
      mine(e.targetId) ? 'hurt' : '']];
    case 'heal': return [[`${who(e.targetId)} ฟื้น +${e.amount} HP จาก ${skillName(e.sourceId, e.unitId)}`, 'mend']];
    case 'miss': return [[`${who(e.unitId)} โจมตี ${who(e.targetId)} — พลาด`, 'whiff']];
    case 'statusApply': return [`${who(e.targetId)} ติด ${STATUS[e.status] ?? e.status}`];
    case 'spawn': return e.t > 0 && companions.includes(e.name) ? [`${e.name} #${e.unitId} กลับมา`] : null;
    case 'death': return [[`${who(e.unitId)} ตาย`, 'hurt']];
    case 'wave': return [`ระลอกใหม่ ${e.count} ตัว`];
    case 'end': return [e.outcome === 'victory' ? 'ชนะ' : e.reason === 'timeout' ? 'แพ้ (หมดเวลา)' : 'แพ้'];
    default: return null;
  }
}

// Hits whose tags are open, by their place in the event list.
const opened = new Set();

// The list is redrawn as the fight plays, so the press is heard by the list and taken as it goes down.
$('log').addEventListener('pointerdown', (e) => {
  if (e.target.closest('.jump')) return jumpTo(e.target.closest('li'));
  const line = e.target.closest('li.tagged');
  if (!line) return;
  const index = Number(line.dataset.index);
  if (!opened.delete(index)) opened.add(index);
  showLog();
});

// From the keyboard there is no pointer to go down.
$('log').addEventListener('click', (e) => {
  if (e.detail === 0 && e.target.closest('.jump')) jumpTo(e.target.closest('li'));
});

/** How long before an event a jump to it starts: about the longest wind-up there is. */
const LEAD_MS = 800;

function jumpTo(line) {
  waiting = 0;
  clock.approach(fight.events[Number(line.dataset.index)].t, LEAD_MS);
  seekTo(clock.shown);
}

let logged = '';

function showLog() {
  // Only when there is something new, so that a button in it can be reached while the fight plays.
  const now = `${state.index}/${[...opened]}`;
  if (now === logged) return;
  logged = now;
  const lines = [];
  for (let i = state.index - 1; i >= 0 && lines.length < 8; i--) {
    const e = fight.events[i];
    const parts = describe(e);
    if (parts) lines.push({ i, t: e.t, type: e.type, parts, tags: e.tags });
  }
  $('log').replaceChildren(...lines.map(({ i, t, type, parts, tags }) => el('li',
    { className: tags ? `${type} tagged` : type, title: tags ? 'กดเพื่อดู tag' : '' },
    el('time', { textContent: `${seconds(t)}s` }),
    el('p', {}, ...parts.map((part) => (typeof part === 'string' ? part
      : el('span', { className: part[1], textContent: part[0] }))),
    ...(tags && opened.has(i) ? [el('span', { className: 'tags' },
      ...tags.map((tag) => el('span', { className: 'tag', title: tag.axisName, textContent: tag.name })))] : [])),
    el('button', { type: 'button', className: 'jump', title: 'ดูตั้งแต่ก่อนเหตุการณ์นี้เล็กน้อย', ariaLabel: `ดูเหตุการณ์ที่ ${seconds(t)} วินาที` },
      icon('replay')))));
  [...$('log').children].forEach((node, n) => { node.dataset.index = lines[n].i; });
  tabLabel('log', `เหตุการณ์ล่าสุด (${lines.length})`);
}

const tabLabel = (panel, label) => {
  const node = $('panels').querySelector(`[data-panel="${panel}"]`);
  if (node.textContent !== label) node.textContent = label;
};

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
  const won = fight.outcome === 'victory';
  $('result').className = won ? '' : 'lost';
  $('result').replaceChildren(
    icon(won ? 'emoji_events' : 'skull'),
    el('div', {},
      el('b', { textContent: `ผล: ${outcome} ใน ${seconds(fight.durationMs)} วิ` }),
      el('p', { textContent: `HP เหลือ ${left}% · กำจัดศัตรู ${enemies.filter((u) => u.dead).length}/${enemies.length} ตัว` })),
    el('span', { className: 'verdict', textContent: won ? 'WIN' : 'LOSE' }));
  tabLabel('unused', `สกิลไม่ได้ใช้ (${s.unused.length})`);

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

// 3D unless 2D was the last choice. A link may ask for one of them, which is not a choice to remember.
function firstView() {
  if (['2d', '3d'].includes(asked.get('view'))) return asked.get('view');
  try {
    return localStorage.getItem(VIEW) === '2d' ? '2d' : '3d';
  } catch {
    return '3d';
  }
}

function chooseView(name) {
  wanted = name;
  try {
    localStorage.setItem(VIEW, name);
  } catch {
    // Not remembered; it holds until the page is closed.
  }
  if (name === '2d') view.leave();
  else if (fight) view.bring(fight, skillNames);
  else view.warm();
  showView();
}

// The 3D board came, went or failed: the clock gets or loses the time its scene has around the fight.
function viewChanged() {
  if (view.status === 'ready') {
    clock.room(-view.board.start, view.board.end - fight.durationMs);
    if (waiting) clock.restart();
  } else {
    clock.room(0, 0);
  }
  if (view.status !== 'loading') waiting = 0;
  showView();
  if (fight) seekTo(clock.shown);
}

let small = null; // the small window, while it is open

function showView() {
  for (const b of $('views').children) {
    b.classList.toggle('on', b.dataset.view === wanted);
    b.setAttribute('aria-pressed', b.dataset.view === wanted);
  }
  const ready = view.status === 'ready';
  $('board').hidden = ready;
  $('board3d').hidden = !ready || !!small;
  $('away').hidden = !ready || !small;
  $('viewNote').textContent = view.status === 'loading' ? 'กำลังโหลด 3D…' : view.note;
  $('viewNote').classList.toggle('trouble', view.status === 'failed');
  $('mini').hidden = $('calm').hidden = $('quality').hidden = wanted !== '3d';
  const canFloat = 'documentPictureInPicture' in window && window.top === window;
  $('mini').disabled = !ready || !!small || !canFloat;
  $('mini').title = canFloat ? 'กระดานลอยอยู่บนสุดของจอ'
    : 'ใช้ได้เมื่อเปิดหน้านี้ตรงๆ ใน Chrome หรือ Edge บนคอมพิวเตอร์';
  $('calm').disabled = $('quality').disabled = !view.board;
  $('quality').value = view.board?.quality ?? 'auto';
  const calm = view.board?.calm ?? false;
  $('calm').classList.toggle('on', calm);
  $('calm').setAttribute('aria-pressed', calm);
}

async function openSmall() {
  try {
    small = await view.board.openSmall(() => {
      small = null;
      drawFrom(window);
      showView();
    });
    drawFrom(small);
  } catch (error) {
    $('viewNote').textContent = `เปิดหน้าต่างเล็กไม่ได้: ${error.message}`;
    return;
  }
  showView();
}

function openPanel(name) {
  for (const b of $('panels').children) b.classList.toggle('on', b.dataset.panel === name);
  for (const p of document.querySelectorAll('.panel')) p.hidden = p.id !== name;
}

function refresh() {
  if (view.status !== 'ready') draw();
  if (!fight) return;
  $('seek').value = time;
  $('clock').textContent = `${seconds(time)} / ${seconds(fight.durationMs)} วิ`;
  playLabel();
  showLog();
  // The result and its tables stay closed until the replay reaches the end.
  const done = time >= fight.durationMs;
  $('result').hidden = !done;
  for (const b of $('panels').children) b.disabled = !done && b.dataset.panel !== 'log';
  if (!done) openPanel('log');
}

function playLabel() {
  const label = clock.playing ? 'หยุด' : 'เล่น';
  if ($('play').dataset.label === label) return;
  $('play').dataset.label = label;
  $('play').replaceChildren(icon(clock.playing ? 'pause' : 'play_arrow'), label);
}

// Puts the page at a moment of the fight. The clock is left alone: the scene may be before or after it.
function seekTo(t) {
  time = t;
  state = stateAt(fight.events, time);
  refresh();
}

function seek(t) {
  waiting = 0;
  clock.seek(t);
  seekTo(clock.shown);
}

const gaps = []; // between pictures, for ?stats=1
let drawn = 0;
let told = 0;

function frame(now) {
  if (waiting && now > waiting) waiting = 0;
  if (fight && !waiting) {
    const moving = clock.playing;
    clock.tick(now - previous);
    if (moving) {
      time = clock.shown;
      advance(state, fight.events, time);
      refresh();
    }
  }
  previous = now;
  if (view.status === 'ready' && !(small && now - drawn < MINI_FRAME_MS)) {
    gaps.push(now - drawn);
    drawn = now;
    view.draw(clock.t);
  }
  if (asked.get('stats') === '1' && now - told > 500) {
    told = now;
    showStats(performance.now() - now);
  }
}

function showStats(cost) {
  if (view.status !== 'ready') {
    $('stats').textContent = '';
    return;
  }
  const recent = gaps.splice(0).filter((ms) => ms < 1000);
  const mean = recent.reduce((sum, ms) => sum + ms, 0) / Math.max(1, recent.length);
  const n = view.board.counts();
  $('stats').textContent = `${Math.round(1000 / Math.max(1, mean))} fps · วาด ${cost.toFixed(1)} ms · ภาพ ${n.quality} · draw call ${n.drawCalls} · `
    + `mesh ${n.meshes} · material ${n.materials} · texture ${n.textures}`;
}

// Frames come from the window the board is in: a page that is covered gets none of its own.
let host = window;
let coming = 0;

function schedule() {
  coming = host.requestAnimationFrame(() => {
    frame(performance.now());
    schedule();
  });
}

function drawFrom(next) {
  host.cancelAnimationFrame(coming);
  host = next;
  schedule();
}

async function json(url, options) {
  const response = await fetch(url, options);
  const body = await response.json();
  if (!response.ok) throw new Error(body.error ?? response.statusText);
  return body;
}

// --- fights for looking at effects (showcase.json)

let samples = new Map(); // by the value of their option
const OWN = '__own';

/** What a sample with enemies of its own is up against, in words. */
const lineup = ({ draft }) => draft.encounters[0].waves
  .map((w) => w.enemies.map((e) => `${looks.enemies[e.enemy]?.label ?? e.enemy} ${e.count}`).join(', ')).join(' แล้ว ');
const headcount = ({ draft }) => draft.encounters[0].waves.flatMap((w) => w.enemies).reduce((sum, e) => sum + e.count, 0);

// The boxes above the board always say what will be fought: a sample puts its own stage and enemies there.
function chooseBuild() {
  const sample = samples.get($('build').value);
  const own = sample?.play;
  const added = $('preset').querySelector(`[value="${OWN}"]`);
  if (own) {
    const option = new Option(`ของตัวอย่าง: ${lineup(own)}`, OWN);
    if (added) added.replaceWith(option);
    else $('preset').prepend(option);
    $('preset').value = OWN;
    $('stage').value = own.level;
    $('seed').value = own.seed;
  } else {
    added?.remove();
    if (sample) {
      $('stage').value = sample.stage;
      $('preset').value = sample.preset;
      $('seed').value = sample.seed;
    }
  }
  $('stage').disabled = $('preset').disabled = !!own;
  showHint();
}

function request() {
  const build = $('build').value;
  const sample = samples.get(build);
  const seed = Number($('seed').value);
  if (sample?.play) return ['/api/gm/play', { ...sample.play, seed }];
  const own = sample ? sample.custom : build === '__custom' ? custom : null;
  // A build of an item check fights in the data that check was made with, its drafts over it.
  if (build === '__custom' && tried?.whatif) {
    return [`/api/balance/whatif/${tried.whatif}/fight`, { name: tried.name, stage: Number($('stage').value), preset: $('preset').value, seed }];
  }
  if (build === '__custom' && tried) {
    return ['/api/workshop/try', { ...tried, build: custom, stage: Number($('stage').value), preset: $('preset').value, seed }];
  }
  return ['/api/battle', { build, custom: own, stage: Number($('stage').value), preset: $('preset').value, seed }];
}

let asking = null; // what the fight in hand was asked with, for sharing it
let replaying = null; // the same from a shared link, asked again as it was

let starts = 0; // fights asked for: an answer that comes after a later one was asked for is dropped

async function start(event) {
  event.preventDefault();
  $('error').textContent = '';
  const turn = ++starts;
  try {
    const [path, body] = replaying ?? request();
    replaying = null;
    const answer = await json(path, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
    });
    if (turn !== starts) return;
    opened.clear();
    asking = { path, body };
    fight = answer.replay ?? answer;
  } catch (error) {
    if (turn === starts) $('error').textContent = `เริ่มไฟต์ไม่ได้: ${error.message}`;
    return;
  }
  const own = samples.get($('build').value)?.play;
  // A fight of chosen enemies is not a preset's, whatever the preset box happens to show.
  const chosen = asking.path === '/api/gm/play';
  const preset = chosen ? null
    : own ? { id: 'ของตัวอย่าง', count: headcount(own) } : presets.find((p) => p.id === $('preset').value);
  show(`STAGE ${$('stage').value} // SEED ${$('seed').value}`,
    preset ? ` · ${preset.count} ศัตรู (${preset.id})` : chosen ? ' · ศัตรูที่กำหนดเอง' : '');
}

const showVersion = (content) => { $('version').textContent = content ? `DATA ${content.slice(0, 12)}` : ''; };

// Draws the fight in hand from its start.
function show(where, detail) {
  logged = '';
  board = fight.board;
  showVersion(fight.contentVersion);
  $('where').textContent = where;
  $('caption').textContent = `สนามหกเหลี่ยม ${board.cols}×${board.rows}${detail}`;
  showRoster();
  openPanel('log');
  $('seek').max = fight.durationMs;
  $('seek').disabled = $('play').disabled = false;
  showSummary();
  clock.room(0, 0);
  clock.begin(fight.durationMs);
  seekTo(0);
  if (wanted === '3d') {
    waiting = performance.now() + WAIT_MS;
    view.bring(fight, skillNames);
  }
}

// The kinds of enemy in this fight, with how each looks and what it does.
function showRoster() {
  const names = [...new Set(fight.events.filter((e) => e.type === 'spawn' && e.side === 'enemy').map((e) => e.name))];
  $('roster').replaceChildren(...names.filter((n) => looks.enemies[n]).map((n) => {
    const { label, mark, stroke, about } = looks.enemies[n];
    const shape = el('b', { textContent: mark, ariaHidden: 'true' });
    shape.style.color = stroke;
    return el('li', {}, shape, el('span', {}, el('strong', { textContent: label }), ` ${about}`));
  }));
}

function showHint() {
  $('hint').textContent = groupHint($('preset').value);
}

function group(label, options) {
  const all = document.createElement('optgroup');
  all.label = label;
  all.append(...options);
  return all;
}

async function init() {
  const [known, builds, showcase] = await Promise.all([
    json('/api/presets'), json('/api/test-builds'), json('showcase.json').catch(() => ({ fights: [] })),
    loadLooks(),
  ]);
  // A sample that asks for what the game no longer has is left out and said so; the rest are offered.
  const gone = showcase.fights.map((f) => [f, goneFrom(f, looks.known)]);
  const offered = gone.filter(([, missing]) => !missing.length).map(([f]) => f);
  const left = gone.filter(([, missing]) => missing.length);
  if (left.length) {
    $('left-out').textContent = `ไฟต์ตัวอย่างที่ข้ามไป เพราะเกมไม่มีของที่อ้างถึงแล้ว: ${left.map(([f, missing]) => `${f.name} (${missing.join(', ')})`).join(' · ')}`;
    $('left-out').hidden = false;
  }
  skillNames = known.skillNames;
  companions = known.companions;
  presets = known.presets;
  $('preset').replaceChildren(...presets.map((p) => new Option(`${p.id} (${p.count} ตัว)`, p.id)));
  samples = new Map(offered.map((f) => [f.id, f]));
  $('build').replaceChildren(group('Build ทดสอบ', builds.map((b) => new Option(
    `ทดสอบ: ${b.id} — ${b.skills.map((s) => `${skillName(s.id)} Lv${s.level}`).join(', ')}${b.companion ? ` + ${b.companion}` : ''}`, b.id))),
  group('ตัวอย่างเอฟเฟกต์', offered.map((f) => new Option([f.name, f.skills.map(skillName).join(', ')].filter(Boolean).join(' — '), f.id))));

  canvas.width = (Math.ceil(W * (board.cols + 0.5)) + 16) * SHARPNESS;
  canvas.height = (Math.ceil(HEX * (1.5 * board.rows + 0.5)) + 16) * SHARPNESS;
  ctx.scale(SHARPNESS, SHARPNESS);

  $('setup').addEventListener('submit', start);
  $('build').addEventListener('change', chooseBuild);
  $('preset').addEventListener('change', showHint);
  showHint();
  $('panels').addEventListener('click', (e) => {
    if (e.target.dataset.panel) openPanel(e.target.dataset.panel);
  });
  $('play').addEventListener('click', () => {
    clock.toggle();
    seekTo(clock.shown);
  });
  $('seek').addEventListener('input', () => seek(Number($('seek').value)));
  $('speeds').addEventListener('click', (e) => {
    if (!e.target.dataset.speed) return;
    clock.speed = Number(e.target.dataset.speed);
    for (const b of $('speeds').children) b.classList.toggle('on', b === e.target);
  });
  $('views').addEventListener('click', (e) => {
    if (e.target.dataset.view) chooseView(e.target.dataset.view);
  });
  $('mini').addEventListener('click', openSmall);
  $('calm').addEventListener('click', () => {
    view.board.calm = !view.board.calm;
    showView();
  });
  $('quality').addEventListener('change', (e) => { view.board.quality = e.target.value; });
  if (asked.get('stats') === '1') expose();
  showView();
  playLabel();
  draw();
  // The canvas is drawn again once the web fonts have arrived.
  document.fonts.ready.then(draw);
  schedule();

  showVersion((await (await fetch('/api/version')).json()).content);
  offer(() => asking && { page: 'index.html', kind: 'fight', time: Math.round(time), ...asking });
  if (await openShared()) return;

  // A test fight handed over by the game master's page.
  const handed = location.hash === '#replay' && kept(() => localStorage.getItem('gm-replay'));
  if (handed) {
    const empty = board;
    try {
      fight = handed.fight;
      show('GM TEST', ` · ${handed.title}`);
    } catch {
      fight = null;
      board = empty;
      $('error').textContent = 'เปิดไฟต์จาก GM ไม่ได้: เก็บไว้ในรูปแบบเก่า ให้กดดู replay จากหน้า GM ใหม่';
    }
    return;
  }

  const sent = location.hash === '#custom' && kept(() => sessionStorage.getItem('fight'));
  if (sent && !Array.isArray(sent.custom?.classHistory)) {
    $('error').textContent = 'เปิด build ไม่ได้: เก็บไว้ในรูปแบบเก่า ให้กดสู้จากหน้าจัด Build ใหม่';
  } else if (sent) {
    custom = sent.custom;
    tried = sent.draft ?? null;
    const levels = new Map();
    for (const c of custom.classHistory) levels.set(c, (levels.get(c) ?? 0) + 1);
    const classes = [...levels].map(([c, n]) => `${c} ${n}`).join(' / ');
    $('build').prepend(new Option(`Build ของฉัน: ${custom.name} (${classes})`, '__custom'));
    $('build').value = '__custom';
    $('stage').value = sent.stage;
    // One that names no group takes the one the page starts with.
    if (sent.preset) $('preset').value = sent.preset;
    $('seed').value = sent.seed;
    showHint();
    $('setup').requestSubmit();
    return;
  }

  // Nothing to show yet, so there is time to fetch the 3D board.
  if (wanted === '3d') view.warm();
}

// The paths a shared fight may be asked again with.
const FIGHTS = ['/api/battle', '/api/gm/play', '/api/workshop/try'];

// A fight from a link: asked again as it was, and shown at the moment it was shared.
async function openShared() {
  const link = await shared();
  if (!link) return false;
  const known = (path) => FIGHTS.includes(path) || /^\/api\/balance\/whatif\/[a-z0-9-]+\/fight$/.test(path);
  if (link.error || link.what.kind !== 'fight' || !known(link.what.path)) {
    $('error').textContent = link.error ?? 'ลิงก์นี้ไม่ใช่ไฟต์';
    return true;
  }
  const { path, body, time: at } = link.what;
  if (body.custom) {
    $('build').prepend(new Option(`Build จากลิงก์: ${body.custom.name ?? ''}`, '__custom'));
    custom = body.custom;
    $('build').value = '__custom';
  } else if (typeof body.build === 'string') {
    $('build').value = body.build;
  }
  for (const [box, value] of [['stage', body.stage ?? body.level], ['preset', body.preset], ['seed', body.seed]]) {
    if (value !== undefined && value !== null) $(box).value = value;
  }
  showHint();
  replaying = [path, body];
  await start({ preventDefault() {} });
  if (fight) {
    seek(Math.min(Number(at) || 0, fight.durationMs));
    $('caption').textContent += ` · ${link.note}`;
  }
  return true;
}

// What another page left in the browser; null when there is none or it cannot be read.
function kept(read) {
  try {
    return JSON.parse(read() ?? 'null');
  } catch {
    return null;
  }
}

// For the automated checks, with ?stats=1.
function expose() {
  window.hexbound = {
    view, clock,
    shown: () => time,
    fight: () => fight,
    events: () => fight?.events,
    counts: () => view.board?.counts(),
    cells: () => view.board?.cells(),
    pause(t) {
      clock.playing = false;
      seek(t);
    },
    units: (is3d) => [...(is3d ? view.board.state(clock.t) : state).units.values()]
      .map((u) => ({ id: u.id, hp: u.hp, shield: u.shield, dead: u.dead, cell: u.cell, statuses: [...u.statuses] })),
  };
}

init().catch((error) => { $('error').textContent = `โหลดหน้าไม่ได้: ${error.message}`; });
