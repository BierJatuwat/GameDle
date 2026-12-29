// Whether the dark look holds at each level of quality: going back and forth gives the same picture, changing
// level leaves nothing behind, calm holds the glow back, units stand out from the floor in a large and in a
// small picture, and every page's words can be read. Takes under a minute.
//   (web server running, client built)   node tools/check-mood.mjs <folder for screenshots> [server]
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { chromium } from 'playwright-core';

const out = process.argv[2] ?? 'screens';
const server = process.argv[3] ?? 'http://localhost:5228';
mkdirSync(out, { recursive: true });
let failed = false;
const check = (ok, what) => {
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${what}`);
  failed ||= !ok;
};

const { play } = (await (await fetch(`${server}/showcase.json`)).json()).fights.find((f) => f.id === 'fx-full');
const answer = await fetch(`${server}/api/gm/play`, {
  method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(play),
});
const kept = JSON.stringify({ title: 'ตรวจ', fight: (await answer.json()).replay });
const browser = await chromium.launch({
  channel: 'chrome', headless: false,
  args: ['--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows'],
});
const errors = [];

async function open(address, { quality = 'high', width = 1440, height = 1000 } = {}) {
  const context = await browser.newContext({ viewport: { width, height } });
  const page = await context.newPage();
  page.on('console', (m) => ['error', 'warning'].includes(m.type()) && errors.push(`${address}: ${m.text()}`));
  page.on('pageerror', (e) => errors.push(`${address}: ${e}`));
  // Another theme's file in place of the one in use, to compare with.
  if (process.env.THEME) await page.route('**/themes/*/theme.json', (r) => r.fulfill({ path: process.env.THEME, contentType: 'application/json' }));
  await page.addInitScript(([k, q]) => {
    if (sessionStorage.getItem('checked')) return;
    sessionStorage.setItem('checked', '1');
    localStorage.setItem('gm-replay', k);
    localStorage.setItem('quality', q);
  }, [kept, quality]);
  await page.goto(server + address);
  return page;
}
async function fight(options) {
  const page = await open('/index.html?stats=1#replay', options);
  await page.waitForFunction(() => window.hexbound?.view.status === 'ready', null, { timeout: 60000 });
  return page;
}
const at = async (page, t) => {
  await page.evaluate((time) => window.hexbound.pause(time), t);
  await page.waitForTimeout(250);
};
const picture = async (page) => (await page.locator('#board3d').screenshot()).toString('base64');
// Reads pictures inside the page: how far two are apart, and how light places in one are.
const apart = (page, a, b) => page.evaluate(async (pictures) => {
  const [x, y] = await Promise.all(pictures.map(async (data) => {
    const image = await createImageBitmap(await (await fetch(`data:image/png;base64,${data}`)).blob());
    const brush = new OffscreenCanvas(image.width, image.height).getContext('2d', { willReadFrequently: true });
    brush.drawImage(image, 0, 0);
    return brush.getImageData(0, 0, image.width, image.height).data;
  }));
  // Out of a million points a few on an edge may fall either way; another moment would change thousands.
  let points = 0;
  for (let i = 0; i < x.length; i += 4) if ([0, 1, 2].some((k) => Math.abs(x[i + k] - y[i + k]) > 2)) points++;
  return points;
}, [a, b]);

const MOMENTS = [1200, 4000, 6500, 9000];
async function scrub(quality) {
  const page = await fight({ quality });
  const first = [];
  for (const t of MOMENTS) {
    await at(page, t);
    first.push(await picture(page));
  }
  let most = 0;
  for (let i = MOMENTS.length - 1; i >= 0; i--) {
    await at(page, MOMENTS[i]);
    most = Math.max(most, await apart(page, first[i], await picture(page)));
  }
  check(most <= 40, `${quality}: the same picture going forward and going back at ${MOMENTS.length} moments (at most ${most} points differ)`);
  await at(page, 4000);
  await page.screenshot({ path: join(out, `quality-${quality}.png`) });
  if (quality === 'high') {
    const counts = [];
    for (let i = 0; i < 4; i++) {
      for (const level of ['low', 'medium', 'high']) {
        await page.selectOption('#quality', level);
        await page.waitForTimeout(250);
      }
      counts.push(await page.evaluate(() => window.hexbound.counts()));
    }
    for (const kind of ['meshes', 'materials', 'textures', 'buffers']) {
      check(counts[0][kind] === counts[3][kind], `${kind} stay the same through 12 changes of quality (${counts.map((c) => c[kind]).join(' ')})`);
    }
  }
  await page.context().close();
}

// Units against the floor, by how light they are: head to foot over a cell, against the bare cells of the half it stands on.
async function stand(name, size) {
  const page = await fight(size);
  const ratios = [];
  for (const t of MOMENTS) {
    await at(page, t);
    const data = await picture(page);
    ratios.push(...await page.evaluate(async (shot) => {
      const image = await createImageBitmap(await (await fetch(`data:image/png;base64,${shot}`)).blob());
      const brush = new OffscreenCanvas(image.width, image.height).getContext('2d', { willReadFrequently: true });
      brush.drawImage(image, 0, 0);
      // The middle of each cell; its corners come after it.
      const cells = window.hexbound.cells().filter((_, i) => i % 7 === 0);
      const { cols, playerRows } = window.hexbound.fight().board;
      const wide = Math.abs(cells[1].x - cells[0].x);
      const light = (x, y, half) => {
        const d = brush.getImageData(x - half, y - half, half * 2, half * 2).data;
        const all = [];
        for (let i = 0; i < d.length; i += 4) {
          const [r, g, b] = [d[i], d[i + 1], d[i + 2]].map((v) => ((v /= 255) <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
          all.push(0.2126 * r + 0.7152 * g + 0.0722 * b);
        }
        return all.sort((a, b) => a - b);
      };
      const living = window.hexbound.units(true).filter((u) => !u.dead);
      const taken = new Set(living.map((u) => u.cell.row * cols + u.cell.col));
      const floors = [true, false].map((own) => {
        const bare = cells.filter((_, i) => (i < playerRows * cols) === own && !taken.has(i) && !taken.has(i - cols) && !taken.has(i + cols))
          .map((c) => light(c.x, c.y, Math.max(2, Math.round(wide * 0.15)))).map((l) => l[l.length >> 1]).sort((a, b) => a - b);
        return bare[bare.length >> 1];
      });
      return living.map((u) => {
        const c = cells[u.cell.row * cols + u.cell.col];
        const floor = floors[u.cell.row < playerRows ? 0 : 1];
        // The lightest and the darkest of the body: what sets it apart is whichever is further from the floor.
        const l = light(c.x, c.y - wide * 0.45, Math.max(3, Math.round(wide * 0.38)));
        const against = (v) => (Math.max(v, floor) + 0.05) / (Math.min(v, floor) + 0.05);
        return Math.max(against(l[Math.floor(l.length * 0.9)]), against(l[Math.floor(l.length * 0.1)]));
      });
    }, data));
  }
  ratios.sort((a, b) => a - b);
  const middle = ratios[ratios.length >> 1];
  const low = ratios[Math.floor(ratios.length * 0.1)];
  check(middle >= 2.5, `${name}: units against the floor ${middle.toFixed(2)} to 1 in the middle, ${low.toFixed(2)} for the lowest tenth (${ratios.length} measured)`);
  await at(page, 4000);
  await page.locator('#board3d').screenshot({ path: join(out, `stand-${name}.png`) });
  await page.context().close();
}

async function calm() {
  const page = await open('/play/?view=effects');
  await page.waitForFunction(() => window.hexbound && !document.querySelector('.notice'), null, { timeout: 60000 });
  const bright = async () => {
    await page.evaluate(() => window.hexbound.seek('fireball', 80));
    await page.waitForTimeout(300);
    const data = (await page.locator('canvas').first().screenshot()).toString('base64');
    return page.evaluate(async (shot) => {
      const image = await createImageBitmap(await (await fetch(`data:image/png;base64,${shot}`)).blob());
      const brush = new OffscreenCanvas(image.width, image.height).getContext('2d', { willReadFrequently: true });
      brush.drawImage(image, 0, 0);
      const d = brush.getImageData(0, 0, image.width, image.height).data;
      let sum = 0;
      for (let i = 0; i < d.length; i += 4) sum += d[i] + d[i + 1] + d[i + 2];
      return sum / (d.length / 4) / 3;
    }, data);
  };
  const usual = await bright();
  await page.locator('button:has-text("แสงวาบ")').click();
  const quiet = await bright();
  check(quiet < usual, `with less shaking and flashing an explosion is dimmer (${usual.toFixed(1)} to ${quiet.toFixed(1)})`);
  await page.context().close();
}

// Every piece of text on a page against what is behind it.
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
async function pages() {
  await Promise.all([['editor', '/editor.html'], ['items', '/items.html'], ['gm', '/gm.html'],
    ['replay-2d', '/index.html?view=2d&stats=1#replay'], ['replay-3d', '/index.html?view=3d&stats=1#replay'],
    ['effects', '/play/?view=effects&skill=fireball&t=160']].map(async ([name, address]) => {
    const page = await open(address);
    await page.waitForTimeout(2500);
    if (name.startsWith('replay')) await at(page, 4000);
    await page.screenshot({ path: join(out, `page-${name}.png`) });
    const found = await page.evaluate(words);
    const count = found.pop()[0];
    check(found[0][0] >= 4.5, `${name}: ${count} pieces of text, the faintest ${found[0][0].toFixed(2)} to 1 (${found[0][1]})`);
    await page.context().close();
  }));
}

/** A last argument of "stand" looks only at how units stand out: for trying other lights. */
const only = process.argv[4];
const run = (...parts) => Promise.all(parts.map((p) => p.catch((e) => check(false, e.message.split('\n')[0]))));
if (!only) await run(scrub('high'), scrub('medium'), scrub('low'));
await run(stand('large', {}), stand('small', { width: 360, height: 300 }), calm());
if (!only) await run(pages());
check(errors.length === 0, `nothing on the console${errors.length ? `: ${errors.slice(0, 4).join(' | ')}` : ''}`);
await browser.close();
process.exit(failed ? 1 : 0);
