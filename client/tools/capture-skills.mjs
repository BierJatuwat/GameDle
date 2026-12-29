// Takes pictures of skills at several moments through the effect viewer and lays each skill's out on one
// sheet, so that they can be looked at side by side.
//   (web server running, client built)
//   node tools/capture-skills.mjs <folder> <skill[:weapon[:ms,ms,...]]> ...
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { chromium } from 'playwright-core';

const [out, ...wanted] = process.argv.slice(2);
if (!out || wanted.length === 0) {
  console.error('usage: node tools/capture-skills.mjs <folder> <skill[:weapon[:ms,...]]> ...');
  process.exit(1);
}
const server = process.env.SERVER ?? 'http://localhost:5228';
mkdirSync(out, { recursive: true });

const browser = await chromium.launch({
  channel: 'chrome', headless: false,
  args: ['--disable-background-timer-throttling', '--disable-renderer-backgrounding'],
});
const page = await browser.newPage({ viewport: { width: 1100, height: 760 } });
const sheet = await browser.newPage({ viewport: { width: 1500, height: 800 } });
const errors = [];
page.on('console', (message) => message.type() === 'error' && errors.push(message.text()));
page.on('pageerror', (error) => errors.push(String(error)));

await page.goto(`${server}/play/?view=effects`);
await page.waitForFunction(() => window.hexbound, null, { timeout: 60000 });
const board = page.locator('.board');

for (const spec of wanted) {
  const [skill, weapon = 'melee', times] = spec.split(':');
  await page.evaluate(([id, w]) => window.hexbound.seek(id, 0, w), [skill, weapon]);
  const problem = await page.evaluate(() => window.hexbound.problem());
  if (problem) {
    console.log(`${skill} ${weapon}: ${problem}`);
    continue;
  }
  const span = await page.evaluate(() => window.hexbound.span());
  const moments = times ? times.split(',').map(Number) : [-300, -120, 40, 160, 340, 700].filter((t) => t >= span.start && t <= span.end);
  const pictures = [];
  for (const ms of moments) {
    await page.evaluate(([id, t]) => window.hexbound.seek(id, t), [skill, ms]);
    await page.waitForTimeout(120);
    const box = await board.boundingBox();
    // The middle of the board, where the one looked at and those it reaches stand.
    const clip = {
      x: box.x + box.width * 0.16, y: box.y + box.height * 0.08, width: box.width * 0.68, height: box.height * 0.7,
    };
    pictures.push({ ms, data: (await page.screenshot({ clip })).toString('base64') });
  }
  await sheet.setContent(`<body style="margin:0;background:#111;color:#fff;font:18px sans-serif">
    <div style="display:grid;grid-template-columns:repeat(3,500px)">${pictures.map((p) =>
    `<div style="position:relative"><img src="data:image/png;base64,${p.data}" style="width:500px;display:block">
     <b style="position:absolute;left:8px;top:4px;text-shadow:0 0 4px #000">${skill} ${weapon} ${p.ms} ms</b></div>`).join('')}</div></body>`);
  await sheet.locator('div').first().screenshot({ path: join(out, `${skill}-${weapon}.png`) });
  console.log(`${skill} ${weapon}: ${moments.join(' ')} (${span.start} to ${span.end})`);
}
console.log(errors.length ? `console errors: ${errors.join(' | ')}` : 'no errors on the console');
await browser.close();
