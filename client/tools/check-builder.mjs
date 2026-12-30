// Drives the graph builder in Chrome: choices, a disabled one, saving, the link, a missing thing and deleting.
//   node tools/check-builder.mjs <folder for pictures> <server>
import { chromium } from 'playwright-core';

const [out = 'builder-pictures', server = 'http://localhost:5228'] = process.argv.slice(2);
const browser = await chromium.launch({ channel: 'chrome', headless: false, args: ['--hide-scrollbars'] });
const page = await browser.newPage({ viewport: { width: 1280, height: 900 } });
const errors = [];
page.on('pageerror', (e) => errors.push(e.message));
page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
const wide = () => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
const shot = async (name) => {
  await page.waitForTimeout(400);
  await page.screenshot({ path: `${out}/${name}.jpg`, quality: 80, fullPage: true });
  const over = await wide();
  if (over > 0) errors.push(`${name}: scrolls ${over} px sideways`);
};
const choose = (name, value) => page.selectOption(`app-builder select[name="${name}"]`, value);

await page.goto(`${server}/play/?view=balance&tab=build`);
await page.waitForSelector('app-builder canvas');
await shot('first');
await choose('split', 'class');
await choose('by', 'preset');
await choose('how', 'count');
await choose('shape', 'stack');
await shot('stack');
await choose('value', 'usage');
await choose('split', 'item');
await choose('by', 'line');
await shot('usage-items');
await choose('value', 'stage');
await choose('split', 'preset');
await choose('by', 'class');
await choose('shape', 'line');
await shot('lines');
await page.fill('app-builder input[name="title"]', 'ด่านของแต่ละคลาส');
await page.click('app-builder button[type="submit"]');
await page.waitForSelector('app-builder li a');
const link = await page.getAttribute('app-builder li a', 'href');
await page.goto(`${server}/play/${link}`);
await page.waitForSelector('app-builder canvas');
const shared = await page.$eval('app-builder select[name="shape"]', (s) => s.value);
if (shared !== 'line') errors.push(`the shared link shows ${shared}`);
await page.goto(`${server}/play/?view=balance&tab=build&run=gone&chart=${encodeURIComponent('f_item=no-such-item')}`);
await page.waitForSelector('app-builder [role="alert"]');
await shot('missing');
await page.setViewportSize({ width: 380, height: 800 });
await page.goto(`${server}/play/${link}`);
await page.waitForSelector('app-builder canvas');
await shot('narrow');
await page.click('app-builder li button.danger');
await page.click('app-builder li button.danger');
await page.waitForSelector('app-builder li a', { state: 'detached' });
console.log(errors.length ? errors.join('\n') : 'all steps done, no errors, nothing scrolls sideways');
await browser.close();
