// Takes pictures of the arena alone, in 2D and in 3D, at fixed moments of fixed fights, and compares them
// with pictures taken before: a change to looks or colours of the pages must leave every pixel as it was.
//   (web server running, client built)   node tools/capture-arena.mjs <folder> [server] [folder to compare with]
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { chromium } from 'playwright-core';

const out = process.argv[2] ?? 'arena';
const server = process.argv[3] ?? 'http://localhost:5228';
const before = process.argv[4];
mkdirSync(out, { recursive: true });

// Between them: every kind of enemy, both bosses, a companion, a bow and magic.
const FIGHTS = [
  { build: 'fx-fighter' },
  { build: 'sorcerer-aoe', preset: 'warband', stage: 10, seed: 1 },
  { build: 'sorcerer-aoe', preset: 'hazard', stage: 10, seed: 1 },
  { build: 'sorcerer-aoe', preset: 'single', stage: 10, seed: 1 },
  { build: 'sorcerer-aoe', preset: 'ambush', stage: 10, seed: 1 },
  { build: 'fx-full' },
];
const TIMES = [1200, 4200, 9000];

const browser = await chromium.launch({
  channel: 'chrome', headless: false,
  // Drawn by the processor, so the same scene gives the same points every time.
  args: ['--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows',
    '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--disable-accelerated-2d-canvas'],
});
const context = await browser.newContext({ viewport: { width: 1440, height: 1100 }, reducedMotion: 'reduce' });
await context.addInitScript(() => localStorage.setItem('quality', 'high'));
const page = await context.newPage();
const errors = [];
page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
page.on('pageerror', (e) => errors.push(String(e)));
await page.goto(`${server}/index.html?stats=1`);
await page.waitForFunction(() => window.hexbound);
await page.waitForFunction(() => document.querySelectorAll('#build option').length > 0);

const differing = [];
let taken = 0;
for (const [index, fight] of FIGHTS.entries()) {
  for (const [id, value] of Object.entries(fight)) {
    if (id === 'seed' || id === 'stage') await page.fill(`#${id}`, String(value));
    else await page.selectOption(`#${id}`, String(value));
  }
  await page.evaluate(() => (window.oldFight = window.hexbound.fight(), 1));
  await page.click('#setup button[type=submit], #setup button:not([type=button])');
  await page.waitForFunction(() => window.hexbound.fight() && window.hexbound.fight() !== window.oldFight
    && ['ready', 'failed', 'off'].includes(window.hexbound.view.status), null, { timeout: 60000 });
  for (const view of ['2d', '3d']) {
    await page.click(`[data-view="${view}"]`);
    for (const t of TIMES) {
      await page.evaluate((time) => window.hexbound.pause(time), t);
      await page.waitForTimeout(view === '3d' ? 700 : 200);
      const name = `${index}-${fight.preset ?? fight.build}-${t}-${view}.png`;
      // The board itself: its picture, not the page around it.
      const picture = view === '2d'
        ? Buffer.from((await page.evaluate(() => document.getElementById('board').toDataURL('image/png'))).split(',')[1], 'base64')
        : await page.locator('#board3d').screenshot({ animations: 'disabled' });
      writeFileSync(join(out, name), picture);
      taken++;
      if (before && !(await same(picture, readFileSync(join(before, name))))) differing.push(name);
    }
  }
}

/** How two pictures differ, told apart by their points and not by how the file was packed. */
async function same(a, b) {
  if (a.equals(b)) return true;
  const found = await page.evaluate(async ([x, y]) => {
    const read = async (data) => {
      const image = new Image();
      image.src = `data:image/png;base64,${data}`;
      await image.decode();
      const canvas = new OffscreenCanvas(image.width, image.height);
      const ctx = canvas.getContext('2d');
      ctx.drawImage(image, 0, 0);
      return ctx.getImageData(0, 0, image.width, image.height);
    };
    const [one, two] = [await read(x), await read(y)];
    if (one.width !== two.width || one.height !== two.height) return { said: `size ${one.width}x${one.height} / ${two.width}x${two.height}`, noise: false };
    let points = 0;
    let most = 0;
    let clear = 0;
    for (let i = 0; i < one.data.length; i += 4) {
      const d = Math.max(...[0, 1, 2, 3].map((c) => Math.abs(one.data[i + c] - two.data[i + c])));
      if (d) points++;
      if (d > 2) clear++;
      most = Math.max(most, d);
    }
    // Drawing the same scene twice leaves a handful of points apart; a change of colour moves thousands.
    return points ? { said: `${points} points, at most ${most}`, noise: clear <= 10 && points <= 100 } : null;
  }, [a.toString('base64'), b.toString('base64')]);
  if (found) console.log(`     ${found.said}${found.noise ? ' (drawing noise)' : ''}`);
  return !found || found.noise;
}

await browser.close();
console.log(`${taken} pictures in ${out}`);
if (before) console.log(differing.length ? `differ from ${before}: ${differing.join(', ')}` : `all the same as ${before}`);
if (errors.length) console.log('errors:', errors.slice(0, 10));
process.exitCode = differing.length || errors.length ? 1 : 0;
