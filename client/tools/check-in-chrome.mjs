// Plays the test page in the installed Chrome: the three fights with no error on the console, the floating
// windows, the small window, twenty fights with nothing piling up, and what it costs to draw.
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

const browser = await chromium.launch({
  channel: 'chrome', headless: false,
  args: ['--disable-background-timer-throttling', '--disable-renderer-backgrounding'],
});
const context = await browser.newContext({ viewport: { width: 1920, height: 1080 } });
const page = await context.newPage();
const errors = [];
const outside = [];
let bytes = 0;
page.on('console', (message) => message.type() === 'error' && errors.push(message.text()));
page.on('pageerror', (error) => errors.push(String(error)));
page.on('request', (request) => !request.url().startsWith(server) && !/^(data|blob):/.test(request.url()) && outside.push(request.url()));
page.on('requestfinished', async (request) => {
  if (request.url().includes('/play/')) bytes += (await request.sizes()).responseBodySize;
});

const ready = () => page.waitForFunction(() => window.hexbound && !document.querySelector('.notice'), null, { timeout: 60000 });
const shot = (name) => page.screenshot({ path: join(out, `${name}.png`) });
const at = async (t) => {
  await page.evaluate((time) => window.hexbound.seek(time), t);
  await page.waitForTimeout(250);
};
const load = async (fight, variant) => {
  await page.evaluate(([f, v]) => window.hexbound.load(f, v), [fight, variant ?? 'sword']);
  await ready();
};
const castTimes = (skill) => page.evaluate((id) =>
  window.hexbound.events().filter((e) => e.type === 'cast' && e.skillId === id).map((e) => e.t), skill);

await page.goto(`${server}/play/?stats=1`);
await ready();
await page.waitForTimeout(1500);
console.log(`first load: ${(bytes / 1048576).toFixed(1)} MB`);
check(bytes <= 12 * 1048576, 'first load is at most 12 MB');

// Fight 1: the three skills.
for (const [skill, name, after] of [['fireball', 'fireball-flying', -110], ['fireball', 'fireball-burst', 120],
  ['burning-hands', 'burning-hands', 90], ['cleave', 'cleave', 60]]) {
  const times = await castTimes(skill);
  check(times.length > 0, `fight 1 casts ${skill}`);
  await at(times[times.length - 1] + after);
  await shot(name);
}

// Fight 2: each weapon.
for (const variant of ['sword', 'greatsword', 'bow', 'dual']) {
  await load('weapon', variant);
  const hit = await page.evaluate(() => window.hexbound.events().filter((e) => e.type === 'basicAttack' && e.unitId === 1)[0]?.t);
  check(hit !== undefined, `the ${variant} fight has a blow`);
  await at(hit - 60);
  await shot(`weapon-${variant}`);
}

// Fight 3: the full board.
await load('full');
await at(2600);
await shot('full-board');
check((await page.evaluate(() => window.hexbound.events().filter((e) => e.type === 'spawn').length)) === 14, 'fight 3 has 14 units');

// Two windows, one over the other; keys; the text field rule.
await page.keyboard.press('s');
await page.keyboard.press('l');
await page.waitForSelector('app-window >> nth=1', { state: 'attached' });
await at(6000);
await shot('two-windows');
const zOf = () => page.$$eval('app-window section', (all) => all.map((w) => Number(w.style.zIndex)));
const before = await zOf();
await page.click('app-window >> nth=0 >> h2');
const after = await zOf();
check(before[0] < before[1] && after[0] > after[1], 'a click brings a window to the front');
const bar = await page.$('app-window >> nth=0 >> header');
const from = await bar.boundingBox();
await page.mouse.move(from.x + 60, from.y + 10);
await page.mouse.down();
await page.mouse.move(5000, 4000, { steps: 8 });
await page.mouse.up();
const box = await (await page.$('app-window >> nth=0 >> section')).boundingBox();
check(box.x + box.width <= 1921 && box.y + box.height <= 1081, 'a window cannot be dragged off the screen');
await page.keyboard.press('Escape');
await page.keyboard.press('Escape');
check((await page.$$('app-window')).length === 0, 'Escape closes the windows');

// Play really moves.
await load('duo');
const started = await page.evaluate(() => window.hexbound.time());
await page.waitForTimeout(1500);
check((await page.evaluate(() => window.hexbound.time())) - started > 1000, 'the fight plays by itself');

// The small window.
if (await page.evaluate(() => 'documentPictureInPicture' in window)) {
  const opened = context.waitForEvent('page', { timeout: 10000 }).catch(() => null);
  await page.click('button:has-text("หน้าต่างเล็ก")');
  const small = await opened;
  await page.waitForTimeout(1200);
  const held = await page.evaluate(() => ({
    canvas: !!window.documentPictureInPicture.window?.document.querySelector('canvas'), t: window.hexbound.time(),
  }));
  check(held.canvas, 'the board moves into the small window');
  if (small) {
    await load('full');
    for (const width of [360, 480, 720]) {
      await small.setViewportSize({ width, height: Math.round(width * 0.75) });
      await page.evaluate(() => window.hexbound.seek(2600));
      await page.waitForTimeout(300);
      const outOfView = await page.evaluate(() => {
        const shown = window.documentPictureInPicture.window;
        return window.hexbound.cells().filter((p) => p.x < 0 || p.y < 0 || p.x > shown.innerWidth || p.y > shown.innerHeight).length;
      });
      check(outOfView === 0, `every cell is in view in a small window ${width} wide`);
      await small.screenshot({ path: join(out, `mini-window-${width}.png`) });
    }
  }
  await page.evaluate(() => window.documentPictureInPicture.window.close());
  await page.waitForTimeout(500);
  const back = await page.evaluate(() => ({ canvas: !!document.querySelector('.board canvas'), t: window.hexbound.time() }));
  check(back.canvas, 'closing it brings the board back');
} else {
  console.log('no Document Picture-in-Picture in this browser');
}

// Twenty fights in a row.
const rounds = [];
const list = [['duo'], ['weapon', 'sword'], ['weapon', 'bow'], ['weapon', 'dual'], ['full']];
for (let i = 0; i < 20; i++) {
  const [fight, variant] = list[i % list.length];
  await load(fight, variant);
  for (const t of [0, 1000, 4000, 9000]) await at(t);
  rounds.push(await page.evaluate(() => window.hexbound.counts()));
}
const same = (kind) => [0, 1, 2, 3, 4].map((k) => rounds.slice(10).filter((_, i) => i % 5 === k).map((r) => r[kind]));
for (const kind of ['meshes', 'materials', 'textures']) {
  // The stocks of effect shapes fill up in the first rounds and then stay.
  const steady = same(kind).every(([first, second]) => first === second);
  check(steady, `${kind} do not keep growing (round 10 to 20: ${rounds.slice(10).map((r) => r[kind]).join(' ')})`);
}

// What it costs on the full board at 1080p, playing.
await load('full');
await page.evaluate(() => window.hexbound.seek(0));
await page.click('button:has-text("▶ เล่น")');
const cost = await page.evaluate(() => new Promise((resolve) => {
  const gaps = [];
  let last = performance.now();
  const step = (now) => {
    gaps.push(now - last);
    last = now;
    if (gaps.length < 600) requestAnimationFrame(step);
    else resolve(gaps.slice(5).sort((a, b) => a - b));
  };
  requestAnimationFrame(step);
}));
const mean = cost.reduce((a, b) => a + b, 0) / cost.length;
console.log(`full board 1920x1080: ${(1000 / mean).toFixed(1)} fps, median ${cost[cost.length >> 1].toFixed(1)} ms, ` +
  `99th ${cost[Math.floor(cost.length * 0.99)].toFixed(1)} ms`);
console.log(await page.textContent('.stats'));
console.log(await page.evaluate(() => {
  const gl = document.createElement('canvas').getContext('webgl2');
  return gl.getParameter(gl.getExtension('WEBGL_debug_renderer_info').UNMASKED_RENDERER_WEBGL);
}), '| Chrome', browser.version());

// A narrow screen: one window at a time, over all of it.
await page.setViewportSize({ width: 390, height: 800 });
await page.goto(`${server}/play/?stats=1`);
await ready();
await page.keyboard.press('s');
await page.keyboard.press('l');
await page.waitForTimeout(300);
const open = await page.$$('app-window section');
const full = open.length === 1 && (await open[0].boundingBox());
check(!!full && full.width >= 389 && full.height >= 799, 'a narrow screen shows one window, over all of it');
await shot('narrow-window');
await page.keyboard.press('Escape');

// The second theme, served in place of the first: the page takes its look from the file alone.
await page.setViewportSize({ width: 1920, height: 1080 });
const plain = await (await page.request.get(`${server}/play/themes/test-plain/theme.json`)).body();
await page.route('**/themes/tavern/theme.json', (route) => route.fulfill({ body: plain, contentType: 'application/json' }));
await page.goto(`${server}/play/?stats=1`);
await ready();
await at(3000);
await shot('theme-test-plain');

check(errors.length === 0, `no errors on the console${errors.length ? ': ' + errors.slice(0, 5).join(' | ') : ''}`);
check(outside.length === 0, `nothing is loaded from elsewhere${outside.length ? ': ' + outside[0] : ''}`);
await browser.close();
process.exit(failures.length ? 1 : 0);
