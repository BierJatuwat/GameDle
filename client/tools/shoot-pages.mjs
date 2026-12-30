// Pictures of every page of the web, wide and narrow, in the installed Chrome, saying which page scrolls
// sideways or put an error in the console. For comparing how the pages look before and after a change.
//   (web server running, client built)   node tools/shoot-pages.mjs <folder> [server] [--gm]
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { chromium } from 'playwright-core';

const out = process.argv[2] ?? 'pages';
const server = process.argv[3] ?? 'http://localhost:5228';
const gm = process.argv.includes('--gm');
mkdirSync(out, { recursive: true });

const settle = (page, ms = 900) => page.waitForTimeout(ms);
const replay = async (page, view) => {
  await page.goto(`${server}/index.html?stats=1`);
  await page.waitForFunction(() => window.hexbound && document.querySelectorAll('#build option').length > 0);
  await page.click(`[data-view="${view}"]`);
  // HANDED is a fight as the build page hands one over: a build of one's own with the group it meets.
  const handed = process.env.HANDED;
  if (handed) {
    await page.evaluate((fight) => sessionStorage.setItem('fight', fight), handed);
    await page.goto(`${server}/index.html?stats=1&again=1#custom`);
  } else {
    await page.click('#setup button[type=submit], #setup button:not([type=button])');
  }
  await page.waitForFunction(() => window.hexbound.fight() && ['ready', 'failed', 'off'].includes(window.hexbound.view.status), null, { timeout: 60000 });
  await page.evaluate(() => window.hexbound.pause(4000));
  await settle(page);
};
const open = (path, ready) => async (page) => {
  await page.goto(server + path);
  if (ready) await page.waitForSelector(ready, { timeout: 30000 });
  await settle(page);
};
const tab = (path, name) => async (page) => {
  await open(path, '#tabs button')(page);
  await page.click(`[data-tab="${name}"]`);
  await settle(page);
};

const PAGES = {
  'replay-2d': (page) => replay(page, '2d'),
  'replay-3d': (page) => replay(page, '3d'),
  editor: open('/editor.html', '#tree #rows *'),
  items: open('/items.html', 'main *'),
  reports: open('/reports.html', 'main'),
  effects: open('/play/?view=effects', 'select, canvas'),
  balance: open('/play/?view=balance', 'main, app-root *'),
  ...(gm ? { gm: open('/gm.html', 'main *'), 'gm-maker': tab('/gm.html', 'items') } : {}),
};

const browser = await chromium.launch({
  channel: 'chrome', headless: false,
  args: ['--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows'],
});
const trouble = [];
for (const [width, height] of [[1280, 900], [380, 800]]) {
  const context = await browser.newContext({ viewport: { width, height }, reducedMotion: 'reduce' });
  for (const [name, go] of Object.entries(PAGES)) {
    const page = await context.newPage();
    page.on('console', (m) => m.type() === 'error' && trouble.push(`${name} ${width}: ${m.text()}`));
    page.on('pageerror', (e) => trouble.push(`${name} ${width}: ${e}`));
    try {
      await go(page);
      const over = await page.evaluate(() => document.documentElement.scrollWidth - innerWidth);
      if (over > 0) trouble.push(`${name} ${width}: scrolls sideways by ${over}px`);
      await page.screenshot({ path: join(out, `${name}-${width}.png`), fullPage: true });
    } catch (error) {
      trouble.push(`${name} ${width}: ${error.message.split('\n')[0]}`);
    }
    await page.close();
  }
  await context.close();
}
await browser.close();
console.log(trouble.length ? trouble.join('\n') : 'no errors, nothing scrolls sideways');
