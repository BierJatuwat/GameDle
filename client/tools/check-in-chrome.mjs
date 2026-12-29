// Plays the replay page in the installed Chrome, in 2D and in 3D: opened by itself, from the build editor
// and inside the game master's page; every way 3D can be missing; that both show the same fight; and that
// nothing piles up. Takes about a minute.
//   (web server running, client built)   node tools/check-in-chrome.mjs <folder for screenshots>
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { chromium } from 'playwright-core';

const out = process.argv[2] ?? 'screens';
const server = process.argv[3] ?? 'http://localhost:5228';
mkdirSync(out, { recursive: true });

const failures = [];
const check = (ok, what) => {
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${what}`);
  if (!ok) failures.push(what);
};
const post = async (path, body) => {
  const answer = await fetch(server + path, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  });
  if (!answer.ok) throw new Error(`${path}: ${await answer.text()}`);
  return answer.json();
};

const browser = await chromium.launch({
  channel: 'chrome', headless: false,
  args: ['--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows'],
});
const errors = [];

// A visitor of its own, with what an earlier page left in the browser.
async function visit(address, { local = {}, session = {}, width = 1440, height = 1000, before, quiet = false } = {}) {
  const context = await browser.newContext({ viewport: { width, height } });
  const page = await context.newPage();
  const seen = { play: [], battles: 0, outside: [] };
  if (!quiet) {
    page.on('console', (m) => m.type() === 'error' && errors.push(`${address}: ${m.text()}`));
    page.on('pageerror', (e) => errors.push(`${address}: ${e}`));
  }
  page.on('request', (r) => {
    const url = r.url();
    if (url.includes('/play/')) seen.play.push(url);
    if (url.includes('/api/battle')) seen.battles++;
    if (!url.startsWith(server) && !/^(data|blob):/.test(url) && !/fonts\.(googleapis|gstatic)\.com/.test(url)) seen.outside.push(url);
  });
  await context.addInitScript(([l, s]) => {
    if (sessionStorage.getItem('checked')) return;
    sessionStorage.setItem('checked', '1');
    for (const [k, v] of Object.entries(l)) localStorage.setItem(k, v);
    for (const [k, v] of Object.entries(s)) sessionStorage.setItem(k, v);
  }, [local, session]);
  if (before) await before(page, context);
  await page.goto(server + address);
  await page.waitForFunction(() => window.hexbound || !location.search.includes('stats'));
  return { page, context, seen };
}

const settled = (page) => page.waitForFunction(() => ['ready', 'failed', 'off'].includes(window.hexbound.view.status)
  && window.hexbound.fight(), null, { timeout: 30000 });
const go = async (page, options = {}) => {
  for (const [id, value] of Object.entries(options)) {
    if (id === 'seed') await page.fill('#seed', String(value));
    else await page.selectOption(`#${id}`, String(value));
  }
  const old = await page.evaluate(() => (window.oldFight = window.hexbound.fight(), 1));
  await page.click('#setup button[type=submit], #setup button:not([type=button])');
  if (old) await page.waitForFunction(() => window.hexbound.fight() && window.hexbound.fight() !== window.oldFight);
  await settled(page);
};
const now = (page) => page.evaluate(() => {
  const { clock, view, shown } = window.hexbound;
  return {
    t: clock.t, shown: shown(), playing: clock.playing, speed: clock.speed, status: view.status, note: view.note,
    kept: localStorage.getItem('replay-view'),
    flat: document.getElementById('board').offsetWidth > 0, deep: document.getElementById('board3d').offsetWidth > 0,
  };
});
const shot = (page, name) => page.screenshot({ path: join(out, `${name}.png`) });
const at = async (page, t) => {
  await page.evaluate((time) => window.hexbound.pause(time), t);
  await page.waitForTimeout(300);
};

const showcase = (await (await fetch(`${server}/showcase.json`)).json()).fights;
const full = showcase.find((f) => f.id === 'fx-full').play;
const waves = structuredClone(full);
waves.draft.encounters[0].waves.push({ enterWhenLeft: 3, enemies: [{ enemy: 'grunt', count: 4, levelOffset: 0, hpScaleBp: 10000, atkScaleBp: 5000, variant: 'normal' }] });
const manyWaves = (await post('/api/gm/play', waves)).replay;
const handed = (fight, title = 'ตรวจ') => ({ 'gm-replay': JSON.stringify({ title, fight }) });

// --- by itself, first visit: 3D
async function direct() {
  const { page, seen, context } = await visit('/index.html?stats=1');
  await page.waitForFunction(() => window.hexbound.view.board);
  await page.waitForTimeout(300);
  await go(page, { build: 'sorcerer-aoe', preset: 'swarm' });
  let s = await now(page);
  check(s.status === 'ready' && s.deep && !s.flat, 'a first visit shows the fight in 3D');
  const files = await page.evaluate(() => performance.getEntriesByType('resource').filter((r) => r.name.includes('/play/')).map((r) => r.encodedBodySize));
  console.log(`     3D chosen: ${(files.reduce((a, b) => a + b, 0) / 1048576).toFixed(1)} MB in ${files.length} files`);
  await page.evaluate(() => { window.hexbound.clock.restart(); window.hexbound.clock.playing = true; });
  await page.waitForTimeout(250);
  s = await now(page);
  check(s.t < 0 && s.shown === 0 && (await page.textContent('#clock')).startsWith('0.0'), 'the armies stand ready while the clock says 0.0');

  // Switching in the middle.
  await page.click('#speeds [data-speed="2"]');
  await page.evaluate(() => { window.hexbound.clock.t = 3000; });
  const asked = seen.battles;
  for (const playing of [true, false]) {
    if (!playing) await page.click('#play');
    for (const name of ['2d', '3d']) {
      const [before, after, gone] = await page.evaluate((n) => {
        const { clock } = window.hexbound;
        const was = [clock.t, clock.speed, clock.playing];
        const start = performance.now();
        document.querySelector(`[data-view="${n}"]`).click();
        return [was, [clock.t, clock.speed, clock.playing], performance.now() - start];
      }, name);
      check(Math.abs(after[0] - before[0]) <= gone * 2 + 1 && after[1] === 2 && after[2] === playing,
        `to ${name} while ${playing ? 'playing' : 'paused'}: same time, speed and playing`);
      await page.waitForTimeout(100);
      s = await now(page);
      check(name === '2d' ? s.flat && !s.deep : s.deep && !s.flat, `${name} is what is seen`);
    }
  }
  check(seen.battles === asked, 'switching asks the server for nothing');

  // By keyboard.
  await page.focus('[data-view="2d"]');
  await page.keyboard.press('Enter');
  check((await page.getAttribute('[data-view="2d"]', 'aria-pressed')) === 'true' && (await now(page)).flat, 'the switch works from the keyboard');
  await page.click('[data-view="3d"]');

  // The end: the result at once, the scene to its rest.
  await page.evaluate(() => { const { clock } = window.hexbound; clock.t = clock.duration - 100; clock.playing = true; });
  await page.waitForTimeout(500);
  s = await now(page);
  const end = await page.evaluate(() => ({ d: window.hexbound.clock.duration, last: window.hexbound.view.board.end, result: !document.getElementById('result').hidden }));
  check(s.shown === end.d && !s.playing && s.t > end.d && end.result, 'after the end the result is out and the last one still falls');
  await page.waitForTimeout(2000);
  check((await now(page)).t === end.last, 'and it comes to rest');

  // Twenty switches, then new fights.
  const counts = [];
  for (let i = 0; i < 20; i++) {
    await page.click('[data-view="2d"]');
    await page.click('[data-view="3d"]');
    await page.waitForTimeout(40);
    counts.push(await page.evaluate(() => ({ ...window.hexbound.counts(), canvases: document.querySelectorAll('.board-3d').length })));
  }
  for (const kind of ['meshes', 'materials', 'textures', 'buffers', 'canvases']) {
    check(counts[0][kind] === counts[19][kind], `${kind} stay the same over 20 switches (${counts[0][kind]} to ${counts[19][kind]})`);
  }
  const rounds = [];
  for (let i = 0; i < 20; i++) {
    await go(page, { build: i % 2 ? 'fighter-aoe' : 'sorcerer-aoe', seed: 1 + (i % 2) });
    for (const t of [500, 4000, 9000]) await page.evaluate((time) => { window.hexbound.pause(time); window.hexbound.view.draw(time); }, t);
    rounds.push(await page.evaluate(() => window.hexbound.counts()));
  }
  for (const kind of ['meshes', 'materials', 'textures', 'buffers']) {
    check(rounds[8][kind] === rounds[18][kind] && rounds[9][kind] === rounds[19][kind], `${kind} do not grow from fight to fight (${rounds.map((r) => r[kind]).join(' ')})`);
  }
  check(seen.outside.length === 0, `3D loads nothing from elsewhere${seen.outside.length ? `: ${seen.outside[0]}` : ''}`);

  // The small window, and going to 2D while it is open.
  if (await page.evaluate(() => 'documentPictureInPicture' in window)) {
    await page.click('#play');
    const opened = context.waitForEvent('page', { timeout: 5000 }).catch(() => null);
    await page.click('#mini');
    const small = await opened;
    await page.waitForTimeout(500);
    check(await page.evaluate(() => !!window.documentPictureInPicture.window?.document.querySelector('.board-3d')), 'the board moves into the small window');
    const from = (await now(page)).t;
    await page.waitForTimeout(300);
    check((await now(page)).t > from, 'and the fight goes on there');
    if (small) {
      for (const size of [360, 720]) {
        await small.setViewportSize({ width: size, height: Math.round(size * 0.75) });
        await page.waitForTimeout(250);
        const hidden = await page.evaluate(() => {
          const w = window.documentPictureInPicture.window;
          return window.hexbound.cells().filter((p) => p.x < 0 || p.y < 0 || p.x > w.innerWidth || p.y > w.innerHeight).length;
        });
        check(hidden === 0, `every cell is in view ${size} wide`);
      }
      await small.screenshot({ path: join(out, 'small-window.png') });
    }
    await page.click('[data-view="2d"]');
    await page.waitForTimeout(400);
    s = await now(page);
    check(s.flat && await page.evaluate(() => !window.documentPictureInPicture.window && !!document.querySelector('#board3d .board-3d')), 'choosing 2D closes the small window first');
    await page.click('[data-view="3d"]');
    await page.waitForTimeout(200);
    check((await now(page)).deep, 'and 3D comes back in the page');
  }
  await context.close();
}

// --- 2D chosen: as it always was, with nothing of 3D
async function flat() {
  const { page, seen, context } = await visit('/index.html?stats=1', { local: { 'replay-view': '2d' } });
  await go(page, { build: 'fighter-aoe', preset: 'pack' });
  await page.waitForTimeout(800);
  const s = await now(page);
  check(s.flat && s.playing && s.t > 0, '2D chosen before is 2D again, and plays');
  check(seen.play.length === 0, `with 2D nothing is fetched from play/${seen.play.length ? `: ${seen.play[0]}` : ''}`);
  await context.close();
}

// --- a browser that keeps nothing
async function forgetful() {
  const { page, context } = await visit('/index.html?stats=1', {
    before: (p) => p.addInitScript(() => {
      Storage.prototype.getItem = () => { throw new Error('no storage'); };
      Storage.prototype.setItem = () => { throw new Error('no storage'); };
    }),
  });
  await go(page);
  await page.click('[data-view="2d"]');
  check(await page.evaluate(() => document.getElementById('board').offsetWidth > 0), 'the switch works where nothing can be kept');
  await context.close();
}

// --- 3D asked for but not to be had
async function missing() {
  const glb = '**/play/models/**';
  const old = structuredClone(manyWaves);
  delete old.units;
  delete old.looks;
  const cases = [
    ['not built', 'npm run build', (p) => p.route('**/play/**', (r) => r.fulfill({ status: 404, body: 'none' }))],
    ['no WebGL', 'WebGL', (p) => p.addInitScript(() => {
      const real = HTMLCanvasElement.prototype.getContext;
      HTMLCanvasElement.prototype.getContext = function (kind, ...rest) { return /webgl/.test(kind) ? null : real.call(this, kind, ...rest); };
    })],
    ['a model missing', 'โมเดล', (p) => p.route(glb, (r) => r.abort())],
    ['an old fight', 'เก็บไว้ก่อนมี 3D', null, old],
  ];
  await Promise.all(cases.map(async ([name, words, before, fight]) => {
    const { page, context } = await visit(`/index.html?stats=1${fight ? '#replay' : ''}`, {
      local: { 'replay-view': '3d', ...(fight ? handed(fight) : {}) }, before, quiet: true,
    });
    const broke = [];
    page.on('pageerror', (e) => broke.push(String(e)));
    if (!fight) await go(page);
    await page.waitForFunction(() => window.hexbound.view.status === 'failed', null, { timeout: 30000 });
    await page.waitForTimeout(400);
    const s = await now(page);
    check(s.flat && !s.deep && s.note.includes(words) && s.playing && s.t > 0, `${name}: 2D plays, and it says why`);
    check(s.kept === '3d' && (await page.getAttribute('[data-view="3d"]', 'aria-pressed')) === 'true', `${name}: the choice is kept`);
    check(broke.length === 0, `${name}: the page does not break${broke.length ? `: ${broke[0]}` : ''}`);
    await shot(page, `no-3d-${name.replaceAll(' ', '-')}`);
    if (name === 'a model missing') {
      await page.unroute(glb);
      await page.click('[data-view="3d"]');
      await settled(page);
      check((await now(page)).deep, `${name}: pressing 3D tries again`);
    }
    await context.close();
  }));

  const { page, context } = await visit('/index.html?stats=1', { quiet: true });
  await go(page);
  await at(page, 2000);
  await page.evaluate(() => {
    const canvas = document.querySelector('.board-3d').shadowRoot.querySelector('canvas');
    canvas.getContext('webgl2').getExtension('WEBGL_lose_context').loseContext();
  });
  await page.waitForFunction(() => window.hexbound.view.status === 'failed');
  let s = await now(page);
  check(s.flat && s.note.includes('หลุด') && s.t === 2000 && s.kept !== '2d', 'the picture lost midway: 2D at the same time, and it says why');
  await page.click('[data-view="3d"]');
  await settled(page);
  s = await now(page);
  check(s.deep && s.t === 2000, 'the picture lost midway: pressing 3D makes a new board');
  await context.close();
}

// --- a new fight while 3D is still on its way
async function impatient() {
  let hold;
  const held = new Promise((done) => { hold = done; });
  const { page, context } = await visit('/index.html?stats=1', {
    before: (p) => p.route('**/play/models/**', async (r) => { await held; await r.continue(); }),
  });
  await page.click('#setup button:not([type=button])');
  await page.waitForFunction(() => window.hexbound.view.status === 'loading' && window.hexbound.fight());
  const s = await now(page);
  check(s.flat && !s.deep, 'while 3D loads the 2D board is there');
  await page.selectOption('#build', 'fighter-single');
  await page.fill('#seed', '9');
  await page.evaluate(() => { window.oldFight = window.hexbound.fight(); });
  await page.click('#setup button:not([type=button])');
  await page.waitForFunction(() => window.hexbound.fight() !== window.oldFight);
  hold();
  await settled(page);
  const [flatUnits, deepUnits] = await page.evaluate(() => [window.hexbound.units(false), window.hexbound.units(true)]);
  check((await now(page)).deep && flatUnits.length === deepUnits.length
    && await page.evaluate(() => window.hexbound.view.board.end - window.hexbound.fight().durationMs === 2700), 'the later fight is the one on the board');
  await context.close();
}

// --- the same fight either way, at many moments
async function same() {
  const { page, context } = await visit('/index.html?stats=1#replay', { local: handed(manyWaves) });
  await settled(page);
  const compare = async (name) => {
    const wrong = await page.evaluate(() => {
      const { clock, pause, units } = window.hexbound;
      const bad = [];
      for (let k = 0; k <= 40; k++) {
        const t = Math.round((clock.duration * ((k * 17) % 41)) / 40);
        pause(t);
        const [a, b] = [units(false), units(true)].map((all) => JSON.stringify(all.filter((u) => !u.dead).map((u) => [u.id, u.hp, u.cell]).sort((x, y) => x[0] - y[0])));
        if (a !== b) bad.push(t);
      }
      return bad;
    });
    check(wrong.length === 0, `${name}: the living, their HP and cells are the same in 2D and 3D at 41 moments${wrong.length ? ` (not at ${wrong})` : ''}`);
  };
  await compare('two waves');
  await go(page, { build: 'sorcerer-aoe', preset: 'swarm', seed: 3 });
  await compare('swarm');
  await go(page, { build: 'fighter-single', preset: 'boss', seed: 4 }).catch(() => go(page, { build: 'fighter-single', seed: 4 }));
  await compare('fighter');
  await context.close();
}

// --- from the build editor and from the game master's page
async function others() {
  const custom = full.party[0].custom;
  for (const view of ['2d', '3d']) {
    const { page, seen, context } = await visit('/index.html?stats=1#custom', {
      local: { 'replay-view': view }, session: { fight: JSON.stringify({ custom, stage: 8, preset: 'pack', seed: 2 }) },
    });
    await settled(page);
    await page.waitForTimeout(300);
    const s = await now(page);
    check((view === '3d' ? s.deep : s.flat) && s.playing && (view === '3d' || seen.play.length === 0), `from the build editor in ${view}`);
    await context.close();
  }
  for (const view of ['2d', '3d']) {
    const { page, seen, context } = await visit('/gm.html', { local: { 'replay-view': view, ...handed(manyWaves, 'สองระลอก') } });
    await page.evaluate(() => {
      const frame = document.querySelector('dialog iframe');
      frame.src = 'index.html?stats=1#replay';
      frame.closest('dialog').showModal();
    });
    await page.waitForTimeout(500);
    const inside = page.frames().find((f) => f.url().includes('index.html'));
    await inside.waitForFunction((v) => window.hexbound?.fight() && (v === '2d' || window.hexbound.view.status === 'ready'), view, { timeout: 30000 });
    await inside.evaluate(() => window.hexbound.pause(4000));
    await page.waitForTimeout(400);
    const seenThere = await inside.evaluate(() => ({ flat: document.getElementById('board').offsetWidth > 0, deep: document.getElementById('board3d').offsetWidth > 0, mini: document.getElementById('mini').disabled }));
    check(view === '3d' ? seenThere.deep && seenThere.mini : seenThere.flat && seen.play.length === 0, `inside the game master's page in ${view}`);
    await shot(page, `gm-${view}`);
    await context.close();
  }
}

// --- what an older page, or a broken one, left behind
async function leftovers() {
  for (const [name, address, local, session] of [
    ['text that is not JSON', '#replay', { 'gm-replay': '{oops' }, {}],
    ['a fight with nothing in it', '#replay', { 'gm-replay': '{"title":"x","fight":{}}' }, {}],
    ['a build of another shape', '#custom', {}, { fight: '{"custom":{"name":"x"}}' }],
  ]) {
    const { page, context } = await visit(`/index.html?stats=1${address}`, { local, session });
    await page.waitForTimeout(500);
    await go(page);
    check((await now(page)).deep, `${name} does not stop the page`);
    await context.close();
  }
  const { page, context } = await visit('/play/?stats=1');
  check(page.url().includes('/index.html') && (await page.getAttribute('[data-view="3d"]', 'aria-pressed')) === 'true', '/play/ leads to the replay page in 3D');
  await context.close();
  const viewer = await visit('/play/?view=effects');
  await viewer.page.waitForFunction(() => window.hexbound && !document.querySelector('.notice'), null, { timeout: 30000 });
  check(true, 'the page for effects still opens');
  await viewer.context.close();
}

// --- the fights for looking at effects: what is above the board is what is fought, and the skills go off
async function effects() {
  const { page, context } = await visit('/index.html?stats=1');
  const shown = new Set();
  for (const sample of showcase) {
    await go(page, { build: sample.id });
    const had = await page.evaluate(() => ({
      stage: Number(document.getElementById('stage').value), preset: document.getElementById('preset').value,
      seed: Number(document.getElementById('seed').value), locked: document.getElementById('preset').disabled,
      label: document.getElementById('preset').selectedOptions[0].text,
      where: document.getElementById('where').textContent,
      deep: document.getElementById('board3d').offsetWidth > 0,
      cast: [...new Set(window.hexbound.events().filter((e) => ['cast', 'mobility'].includes(e.type)).map((e) => e.skillId))],
      first: window.hexbound.events().find((e) => e.type === 'cast')?.t ?? 0,
    }));
    const { stage, preset, seed } = sample.play ? { stage: sample.play.level, preset: '__own', seed: sample.play.seed } : sample;
    check(had.deep && had.stage === stage && had.preset === preset && had.seed === seed && had.locked === !!sample.play
      && had.where === `STAGE ${stage} // SEED ${seed}` && sample.skills.every((s) => had.cast.includes(s)), `${sample.name}: ${sample.skills.join(', ')} (${had.label})`);
    sample.skills.forEach((s) => shown.add(s));
    if (!sample.play) {
      await at(page, had.first + 120);
      await shot(page, sample.id);
    }
  }
  const scripted = await page.evaluate(() => [...window.hexbound.view.board.scripted]);
  check(scripted.every((s) => shown.has(s)), `all ${scripted.length} skills with an effect of their own are there`);
  await go(page, { build: 'fighter-aoe', preset: 'pack' });
  check(await page.evaluate(() => !document.getElementById('preset').disabled && !document.querySelector('[value="__own"]')), 'a build of one\'s own choosing frees the boxes again');
  await context.close();
}

// --- telling who is who, jumping to an event, and names by weapon
async function readable() {
  const { page, context } = await visit('/index.html?stats=1#replay', { local: handed(manyWaves), width: 1920, height: 1080 });
  await settled(page);
  await at(page, 4000);
  const inside = (code) => page.evaluate((body) => new Function('root', `return ${body}`)(document.querySelector('.board-3d').shadowRoot), code);
  const kinds = await inside("[...root.querySelectorAll('.tag:not([hidden]) .kind:not([hidden]) text')].map((n) => n.textContent).sort().join('')");
  const living = await page.evaluate(() => window.hexbound.units(true).filter((u) => !u.dead).length);
  check(kinds.length > 0 && kinds.length < living, `each enemy has the sign of its kind (${kinds})`);

  // Point at one: words about it, the same as under the board.
  const tag = await inside("(() => { const n = [...root.querySelectorAll('.tag.boss:not([hidden]) .bar')][0].getBoundingClientRect(); return { x: n.x + n.width / 2, y: n.y + 60 }; })()");
  await page.mouse.move(tag.x, tag.y);
  await page.waitForTimeout(150);
  const card = await inside("[...root.querySelectorAll('.card:not([hidden]) > *')].map((n) => n.textContent)");
  const roster = await page.textContent('#roster');
  check(card.length === 4 && /HP \d+ \/ \d+/.test(card[1]) && roster.includes(card[3]), `pointing at a boss tells about it (${card.filter(Boolean).join(' | ')})`);
  await shot(page, 'readable-3d');
  await page.mouse.click(tag.x, tag.y);
  await page.mouse.move(5, 500);
  await page.waitForTimeout(100);
  check(await inside("!root.querySelector('.card').hidden"), 'pressing keeps the words there');
  await page.click('[data-view="2d"]');
  await page.waitForTimeout(100);
  await shot(page, 'readable-2d');

  // The log: a jump in both views, and tags as before.
  for (const view of ['2d', '3d']) {
    await page.click(`[data-view="${view}"]`);
    await at(page, 6000);
    const line = page.locator('#log li').nth(3);
    const t = await line.evaluate((n) => window.hexbound.events()[Number(n.dataset.index)].t);
    await line.locator('.jump').click();
    const s = await now(page);
    check(s.playing && s.t >= t - 800 && s.t < t, `a jump from the log in ${view} starts just before the event`);
  }
  await at(page, 6000);
  await page.locator('#log li.tagged p').first().click();
  check((await page.locator('#log .tags').count()) === 1, 'pressing a line still shows its tags');
  await page.locator('#log li .jump').first().focus();
  await page.keyboard.press('Enter');
  check((await now(page)).playing, 'the jump works from the keyboard');

  // Two with one skill and different weapons.
  const rainer = (weapon, col) => ({ col, row: 1, custom: {
    formatVersion: 1, name: weapon ?? 'sword', classHistory: Array(5).fill('Fighter'), currentJobLevel: 1, characterLevel: 100, ...(weapon ? { weapon } : {}),
    skills: [{ skill: 'power-strike', level: 3 }, { skill: 'piercing-shot', level: 3 }, { skill: 'arrow-rain', level: 1 }],
    loadout: ['arrow-rain'], conditions: { 'arrow-rain': { minTargets: 1 } },
  } });
  const twins = (await post('/api/gm/play', { ...full, party: [rainer(null, 2), rainer('bow', 4)] })).replay;
  await context.close();
  const two = await visit('/index.html?stats=1#replay', { local: handed(twins) });
  await settled(two.page);
  const bow = Number(Object.keys(twins.units).find((id) => twins.units[id].weapon === 'bow'));
  for (const [id, name] of [[bow, 'Arrow Rain'], [Object.keys(twins.units).map(Number).find((i) => twins.units[i].kind === 'character' && i !== bow), 'Blade Flurry']]) {
    const cast = twins.events.find((e) => e.type === 'cast' && e.unitId === id);
    await at(two.page, cast.t);
    const seen = await two.page.evaluate(() => ({
      log: document.getElementById('log').textContent,
      deep: [...document.querySelector('.board-3d').shadowRoot.querySelectorAll('.note.skill:not([hidden])')].map((n) => n.textContent),
    }));
    check(seen.log.includes(`#${id} ใช้ ${name}`) && seen.deep.includes(name), `unit ${id} uses it as ${name}, in the log and in 3D`);
  }
  await shot(two.page, 'two-weapons');
  await two.context.close();
}

// --- pictures, and what it costs to draw
async function pictures() {
  const { page, context } = await visit('/index.html?stats=1', { width: 1920, height: 1080 });
  await go(page, { build: 'sorcerer-aoe', preset: 'swarm', seed: 1 });
  await at(page, 2600);
  await shot(page, 'swarm-3d');
  await page.click('[data-view="2d"]');
  await page.waitForTimeout(150);
  await shot(page, 'swarm-2d');
  await page.click('[data-view="3d"]');
  await page.click('#play');
  const cost = await page.evaluate(() => new Promise((resolve) => {
    const gaps = [];
    let last = performance.now();
    const step = (t) => {
      gaps.push(t - last);
      last = t;
      if (gaps.length < 600) requestAnimationFrame(step);
      else resolve(gaps.slice(5).sort((a, b) => a - b));
    };
    requestAnimationFrame(step);
  }));
  const mean = cost.reduce((a, b) => a + b, 0) / cost.length;
  console.log(`     swarm on 1920x1080: ${(1000 / mean).toFixed(1)} fps, median ${cost[cost.length >> 1].toFixed(1)} ms, 99th ${cost[Math.floor(cost.length * 0.99)].toFixed(1)} ms`);
  console.log(`     ${await page.textContent('#stats')}`);
  console.log('    ', await page.evaluate(() => {
    const gl = document.createElement('canvas').getContext('webgl2');
    return gl.getParameter(gl.getExtension('WEBGL_debug_renderer_info').UNMASKED_RENDERER_WEBGL);
  }), '| Chrome', browser.version());
  await page.setViewportSize({ width: 390, height: 800 });
  await page.waitForTimeout(300);
  check(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'a narrow screen needs no scrolling sideways');
  await shot(page, 'narrow-3d');
  await context.close();
}

// The cost is measured with nothing else going on.
const only = process.argv[4]?.split(',');
const part = async (...parts) => Promise.all(parts.filter((f) => !only || only.includes(f.name)).map((f) => f().catch((error) => check(false, `${f.name}: ${error.message.split('\n')[0]}`))));
await part(pictures);
await part(direct, flat, same);
await part(missing, others, effects);
await part(readable);
await part(leftovers, forgetful, impatient);

check(errors.length === 0, `no errors on the console${errors.length ? `: ${errors.slice(0, 5).join(' | ')}` : ''}`);
await browser.close();
process.exit(failures.length ? 1 : 0);
