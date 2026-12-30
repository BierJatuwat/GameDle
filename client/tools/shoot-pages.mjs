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

const words = () => {
  const brush = new OffscreenCanvas(1, 1).getContext('2d', { willReadFrequently: true });
  const read = (color) => {
    brush.clearRect(0, 0, 1, 1);
    brush.fillStyle = color;
    brush.fillRect(0, 0, 1, 1);
    const [r, g, b, a] = brush.getImageData(0, 0, 1, 1).data;
    return [r, g, b, a / 255];
  };
  const light = (c) => {
    const [r, g, b] = c.map((v) => ((v /= 255) <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
  };
  const over = (a, b) => [0, 1, 2].map((i) => a[i] * a[3] + b[i] * (1 - a[3]));
  const all = [];
  const walk = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  while (walk.nextNode()) {
    const e = walk.currentNode.parentElement;
    // What is switched off is meant to be dim.
    if (!walk.currentNode.textContent.trim() || !e.getClientRects().length || e.closest('option, script, style, svg, button:disabled')) continue;
    const behind = [];
    let solid = 1;
    for (let x = e; x; x = x.parentElement) {
      const style = getComputedStyle(x);
      behind.push(read(style.backgroundColor));
      solid *= Number(style.opacity);
    }
    const back = behind.reverse().reduce((under, c) => over(c, under), [0, 0, 0]);
    const ink = read(getComputedStyle(e).color);
    ink[3] *= solid;
    const [a, b] = [light(over(ink, back)), light(back)].sort((x, y) => y - x);
    all.push([(a + 0.05) / (b + 0.05), `${e.tagName}.${e.className} "${e.textContent.trim().slice(0, 24)}"`]);
  }
  return all.sort((a, b) => a[0] - b[0]).slice(0, 5).concat([[all.length, 'count']]);
};
const PAGES = {
  'replay-2d': (page) => replay(page, '2d'),
  'replay-3d': (page) => replay(page, '3d'),
  editor: open('/editor.html', '#tree #rows *'),
  items: open('/items.html', 'main *'),
  reports: open('/reports.html', 'main'),
  effects: async (page) => {
    await open('/play/?view=effects', 'select')(page);
    await page.waitForFunction(() => !document.body.innerText.includes('กำลังโหลด'), null, { timeout: 60000 });
    await settle(page, 2000);
  },
  balance: open('/play/?view=balance', 'app-root h1'),
  ...Object.fromEntries([['compare', 'เทียบสองรอบ'], ['trend', 'แนวโน้ม'], ['whatif', 'ลองปรับไอเทม'], ['build', 'สร้างกราฟ'], ['runs', 'สั่งรัน']].map(([name, label]) =>
    [`balance-${name}`, async (page) => {
      await open('/play/?view=balance', 'app-root h1')(page);
      await page.getByRole('button', { name: label, exact: true }).or(page.getByRole('tab', { name: label, exact: true })).first().click();
      await settle(page);
    }])),
  ...(gm ? { gm: open('/gm.html', 'main *'), 'gm-maker': tab('/gm.html', 'items') } : {}),
};

const browser = await chromium.launch({
  channel: 'chrome', headless: false, 
  args: ['--hide-scrollbars', '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows'],
});
const trouble = [];
for (const [width, height] of [[1280, 900], [380, 800]]) {
  const context = await browser.newContext({ viewport: { width, height }, reducedMotion: 'reduce' });
  for (const [name, go] of Object.entries(PAGES)) {
    const page = await context.newPage();
    page.on('console', (m) => m.type() === 'error' && trouble.push(`${name} ${width}: ${m.text()} ${m.location().url}`));
    page.on('pageerror', (e) => trouble.push(`${name} ${width}: ${e}`));
    try {
      await go(page);
      const over = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      if (over > 0) trouble.push(`${name} ${width}: scrolls sideways by ${over}px`);
      const faint = await page.evaluate(words);
      faint.pop();
      if (faint.length && faint[0][0] < 4.5) trouble.push(`${name} ${width}: text ${faint[0][0].toFixed(2)} to 1 (${faint[0][1]})`);
      await page.screenshot({ path: join(out, `${name}-${width}.jpg`), type: 'jpeg', quality: 70, fullPage: true });
    } catch (error) {
      trouble.push(`${name} ${width}: ${error.message.split('\n')[0]}`);
    }
    await page.close();
  }
  await context.close();
}
await browser.close();
console.log(trouble.length ? trouble.join('\n') : 'no errors, nothing scrolls sideways');
