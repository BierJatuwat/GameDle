// The formula panel, shared by the build page and the item maker. It works nothing out: every number is the
// server's, which has them from the code the fights run. The page only lays them side by side.

const STORE = 'formula';
const NO_ENEMY = '';
const DEFAULTS = {
  skill: '', target: NO_ENEMY, targetLevel: 1, armor: 0, magicResist: 0, hp: 1000,
  attacker: NO_ENEMY, attackerLevel: 1, attackerSkill: '', damage: 100, type: 'P', assume: false, collapsed: false,
};

function el(tag, props = {}, ...children) {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children.flat().filter((c) => c !== null && c !== undefined && c !== false));
  return node;
}
const span = (className, textContent) => el('span', { className, textContent });
const percent = (bp) => `${Math.round(bp) / 100}%`;
const signed = (bp) => `${bp < 0 ? '−' : '+'}${percent(Math.abs(bp))}`;
const total = (shares) => shares.reduce((sum, s) => sum + s.value, 0);

function read() {
  try { return { ...DEFAULTS, ...JSON.parse(localStorage.getItem(STORE) ?? '{}') }; } catch { return { ...DEFAULTS }; }
}

function keep(settings) {
  try { localStorage.setItem(STORE, JSON.stringify(settings)); } catch { /* private windows may refuse */ }
}

let enemies;
async function enemyList() {
  enemies ??= fetch('/api/gm/content').then((r) => r.json()).then((body) => body.enemies).catch(() => []);
  return enemies;
}

/** A number that may have changed: colour and an arrow, never colour alone. */
// Colour says whether it is good for us, the arrow which way the number went.
function change(before, after, write = String, lowerIsBetter = false) {
  if (before === undefined || before === null || before === after) return span('now', write(after));
  const up = after > before;
  return el('span', {}, span('was', write(before)), ' → ',
    el('span', { className: `now ${up !== lowerIsBetter ? 'up' : 'down'}`, title: up ? 'เพิ่มขึ้น' : 'ลดลง' }, `${up ? '▲' : '▼'} ${write(after)}`));
}

export function formulaPanel(root) {
  const settings = read();
  const open = new Set();
  let asked = 0;
  let timer;
  let query = null;
  let report = null;
  let list = [];

  root.classList.add('formula');
  const controls = el('div', { className: 'formula-controls' });
  const body = el('div', { className: 'formula-body', ariaLive: 'polite' });
  const fold = el('button', { type: 'button', className: 'mini', onclick: () => set('collapsed', !settings.collapsed, false) });
  root.replaceChildren(el('div', { className: 'formula-head' }, el('h3', { textContent: 'แผงสูตร' }), fold), controls, body);

  function set(key, value, again = true) {
    settings[key] = value;
    keep(settings);
    if (again) ask(0);
    else render();
  }

  // A late answer never overwrites a newer one.
  function ask(wait = 150) {
    clearTimeout(timer);
    const turn = ++asked;
    if (!query) return;
    timer = setTimeout(async () => {
      const target = settings.target
        ? { enemy: settings.target, level: settings.targetLevel }
        : { armor: settings.armor, magicResist: settings.magicResist, hp: settings.hp };
      const defence = settings.attacker
        ? { enemy: settings.attacker, level: settings.attackerLevel, skill: settings.attackerSkill || null }
        : { damage: settings.damage, type: settings.type };
      try {
        const response = await fetch('/api/items/preview', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ ...query, attack: { skill: settings.skill || null, target }, defence, assume: settings.assume }),
        });
        const answer = await response.json();
        if (turn !== asked) return;
        if (!response.ok) throw new Error(answer.error ?? response.statusText);
        report = answer;
        render();
      } catch (error) {
        if (turn !== asked) return;
        report = null;
        body.replaceChildren(el('p', { className: 'why', textContent: `คำนวณไม่ได้: ${error.message}` }));
      }
    }, wait);
  }

  function number(key, label, min, max) {
    const input = el('input', { type: 'number', min, max, value: settings[key] });
    input.addEventListener('input', () => {
      if (input.value !== '') set(key, Math.min(max, Math.max(min, Math.round(Number(input.value)))));
    });
    return el('label', {}, span('', label), input);
  }

  function choose(key, label, options) {
    const input = el('select', { onchange: () => { set(key, input.value); renderControls(); } });
    for (const [value, text] of options) input.append(new Option(text, value, false, value === settings[key]));
    return el('label', {}, span('', label), input);
  }

  function renderControls() {
    const foes = [[NO_ENEMY, 'กำหนดเอง'], ...list.map((e) => [e.id, `${e.name}${e.boss ? ' (บอส)' : ''}`])];
    const mine = [['', 'ตีธรรมดา'], ...(report?.skills ?? []).map((s) => [s.id, `${s.name} Lv.${s.value}`])];
    const theirs = [['', 'ตีธรรมดา'], ...(report?.enemySkills ?? []).map((s) => [s.id, s.name])];
    const assume = el('input', { type: 'checkbox', checked: settings.assume });
    assume.addEventListener('change', () => set('assume', assume.checked));
    controls.replaceChildren(
      el('fieldset', {}, el('legend', { textContent: 'โจมตี' }),
        choose('skill', 'ท่า', mine), choose('target', 'เป้า', foes),
        settings.target ? number('targetLevel', 'เลเวลเป้า', 1, 200)
          : [number('armor', 'armor', 0, 100000), number('magicResist', 'MR', 0, 100000)]),
      el('fieldset', {}, el('legend', { textContent: 'ถูกโจมตี' }),
        choose('attacker', 'ผู้โจมตี', foes),
        settings.attacker ? [number('attackerLevel', 'เลเวล', 1, 200), choose('attackerSkill', 'ท่าของมัน', theirs)]
          : [number('damage', 'ดาเมจก่อนเกราะ', 0, 1000000), choose('type', 'ชนิด', [['P', 'กายภาพ'], ['M', 'เวท']])]),
      el('label', { className: 'assume' }, assume, span('', 'สมมติว่าเงื่อนไขเป็นจริง')));
  }

  // One line of the sum: what it is, the numbers, a sentence, and where they come from.
  function line(key, title, before, after, write, explain, from = [], lowerIsBetter = false) {
    const row = el('div', { className: 'formula-line' },
      el('b', { textContent: title }), change(before, after, write, lowerIsBetter));
    if (settings.collapsed) return row;
    const details = el('details', { open: open.has(key) },
      el('summary', { textContent: explain, title: from.join('\n') }),
      from.length ? el('ul', {}, from.map((text) => el('li', { textContent: text }))) : el('p', { textContent: 'ไม่มีโบนัสเพิ่ม' }));
    details.addEventListener('toggle', () => (details.open ? open.add(key) : open.delete(key)));
    row.append(details);
    return row;
  }

  function attackLines(before, after) {
    const [a, b] = [before.blows[0], after.blows[0]];
    const rows = [];
    if (!b) return [el('p', { textContent: 'ท่านี้ไม่ทำดาเมจ' })];
    const atk = b.atk;
    rows.push(line('atk', `ATK (${atk.type})`, a?.atk.total, atk.total, String,
      `(คลาส ${atk.class} + ไอเทม ${total(atk.items)}) × (1 + ${atk.stat} ${percent(atk.statBp)}) = ${atk.beforeFight}`
      + (atk.total === atk.beforeFight ? '' : ` แล้วผลในสนามทำให้เป็น ${atk.total}`), [
        `คลาส: ${atk.class}`,
        ...atk.items.map((s) => `ไอเทม ${s.name}: ${s.value}`),
        `${atk.stat} ${atk.statPoints} แต้ม (รวมจากไอเทม): +${percent(atk.statBp)}`,
        ...atk.fightFlat.map((s) => `ติดตัว ${s.name}: +${s.value}`),
        ...atk.fightPercent.map((s) => `ติดตัว ${s.name}: ${signed(s.value)}`),
      ]));
    const s = b.steps;
    rows.push(line('skill', 'สกิล', a?.steps.afterSkill, s.afterSkill, String,
      `ATK ${s.atk} × ${percent(s.skillBp)} ของท่า "${b.name}" = ${s.afterSkill}`));
    rows.push(line('bonus', 'โบนัส', a?.steps.afterTaken, s.afterTaken, String,
      `× (1 ${s.dealtBp < 0 ? '−' : '+'} ${percent(Math.abs(s.dealtBp))} ของเรา) × (1 ${s.takenBp < 0 ? '−' : '+'} ${percent(Math.abs(s.takenBp))} ของเป้า) = ${s.afterTaken}`,
      [...b.dealt.map((x) => `ดาเมจของเรา ${x.name}: ${signed(x.value)}`), ...b.taken.map((x) => `เป้ารับ ${x.name}: ${signed(x.value)}`)]));
    rows.push(line('armor', 'เกราะ', a?.steps.result, s.result, String,
      `${s.afterVariance} × ${s.armorConstant} ÷ (${s.armorConstant} + ${s.defense}) = ${s.result} (ที่ปลายบนของการสุ่ม)`,
      [`เกราะของเป้าหลังเจาะ: ${s.defense}`, `หายไปเพราะเกราะ: ${s.afterVariance - s.result}`]));
    rows.push(line('hit', 'ต่อลูก', a?.average, b.average, String,
      `สุ่ม ${b.low}–${b.high}, คริ ${b.crit} (โอกาส ${percent(b.critChanceBp)}), โอกาสโดน ${percent(b.hitChanceBp)}`,
      [...b.critChanceFrom.map((x) => `โอกาสคริ ${x.name}: ${signed(x.value)}`), ...b.critDamageFrom.map((x) => `ดาเมจคริ ${x.name}: ${signed(x.value)}`)]));
    rows.push(line('use', 'ต่อการใช้ (เฉลี่ย)', before.average, after.average, String,
      `${after.blows.length} ลูก, รวมโอกาสโดนและคริแล้ว: ต่ำสุด ${after.least}, สูงสุด ${after.most}`,
      after.blows.map((x, i) => `ลูกที่ ${i + 1} ${x.name}${x.offHand ? ' (มือรอง)' : ''}${x.periodic ? ' (ต่อเนื่อง)' : ''}: ${x.average}`)));
    rows.push(line('dps', 'DPS (ประมาณ)', before.perSecond, after.perSecond, String,
      `ใช้ทุก ${after.waitMs} ms ไม่นับการเดินและการเลือกเป้า`));
    return rows;
  }

  function defenceLines(before, after) {
    return [
      line('taken', 'โดนจริง', before.taken, after.taken, String,
        `ก่อนเกราะ ${after.raw}${after.other ? ` → โบนัส${after.other > 0 ? 'ลด' : 'เพิ่ม'} ${Math.abs(after.other)}` : ''}`
          + ` → สุ่มได้สูงสุด ${after.rolled} → เกราะหัก ${after.armor} → เหลือสูงสุด ${after.rolled - after.armor} (เฉลี่ย ${after.taken})`,
        after.blows.flatMap((b) => [...b.dealt.map((x) => `ผู้โจมตี ${x.name}: ${signed(x.value)}`), ...b.taken.map((x) => `เรา ${x.name}: ${signed(x.value)}`)]), true),
      line('points', 'เกราะที่ใช้', before.points, after.points, String, `ลดดาเมจ ${percent(after.reducedByArmorBp)}`),
      line('hp', 'HP', before.hp, after.hp, String, `โล่เริ่มต้น ${after.shield}, หลบ ${percent(after.evasionBp)}`),
      line('hits', 'โดนได้กี่ครั้ง', before.hits, after.hits, String, '(HP + โล่) ÷ ดาเมจที่โดน ปัดขึ้น ไม่นับการหลบและการรักษา'),
      line('ehp', 'HP ประสิทธิผล', before.effectiveHp, after.effectiveHp, String, 'HP × (100 + เกราะ) ÷ 100'),
    ];
  }

  function notes(side) {
    const out = [];
    if (side.chances.length) {
      out.push(el('h4', { textContent: 'โอกาสเกิด (ไม่รวมในดาเมจหลัก)' }), el('ul', {}, side.chances.map((c) => el('li', {
        textContent: `${c.source}: ${c.text}${c.chanceBp ? ` — โอกาส ${percent(c.chanceBp)}` : ''}${c.cooldownMs ? `, พัก ${c.cooldownMs / 1000} วิ` : ''}`
          + `${c.damage === null ? '' : `, แรง ${c.damage} เฉลี่ยต่อครั้ง ${c.average}`}. ${c.note}`,
      }))));
    }
    if (side.effects.length) {
      out.push(el('h4', { textContent: 'ผลของไอเทมที่ใส่' }), el('ul', {}, side.effects.map((e) => el('li', {
        className: e.counted ? 'counted' : 'uncounted',
        textContent: `${e.counted ? '✓' : '✗ ไม่รวม'} ${e.source}: ${e.text}${e.note ? ` (${e.note})` : ''}`,
      }))));
    }
    return out;
  }

  function render() {
    fold.textContent = settings.collapsed ? 'ขยาย' : 'ย่อ';
    root.classList.toggle('collapsed', settings.collapsed);
    // Not while a number is being typed: drawing the box again would take the cursor out of it.
    if (!(controls.contains(document.activeElement) && document.activeElement.type === 'number')) renderControls();
    if (!report) return;
    const { before, after } = report;
    body.replaceChildren(
      el('div', { className: 'formula-columns' },
        el('section', {}, el('h4', { textContent: 'โจมตี' }), attackLines(before.attack, after.attack)),
        el('section', {}, el('h4', { textContent: 'รับดาเมจ' }), defenceLines(before.defence, after.defence))),
      ...after.problems.map((p) => el('p', { className: 'why', textContent: p })),
      ...(settings.collapsed ? [] : notes(after)));
  }

  render();
  enemyList().then((all) => { list = all; renderControls(); });

  return {
    /** `next` is a preview request without the sides: build, and position with piece, draft. */
    show(next) {
      query = next;
      ask();
    },
  };
}
