// How long a picture of the fullest fight takes on this machine, at each level of quality. The browser is
// told not to wait for the screen, so that what is measured is the work and not the screen's own pace.
//   (web server running, client built)   node tools/measure-swarm.mjs [server]
// For the everyday browser instead: open index.html?stats=1 and read the line under the board.
import { chromium } from 'playwright-core';

const server = process.argv[2] ?? 'http://localhost:5228';
/** The stretch of the fight that is played for each level, and once before it to warm up. */
const FROM = 1500;
const TO = 9500;

const { play } = (await (await fetch(`${server}/showcase.json`)).json()).fights.find((f) => f.id === 'fx-full');
const answer = await fetch(`${server}/api/gm/play`, {
  method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(play),
});
const fight = (await answer.json()).replay;

const browser = await chromium.launch({
  channel: 'chrome', headless: false,
  args: ['--disable-gpu-vsync', '--disable-frame-rate-limit', '--disable-background-timer-throttling',
    '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows'],
});
for (const quality of ['high', 'medium', 'low']) {
  const page = await (await browser.newContext({ viewport: { width: 1920, height: 1080 } })).newPage();
  await page.addInitScript(([kept, level]) => {
    localStorage.setItem('gm-replay', kept);
    localStorage.setItem('quality', level);
  }, [JSON.stringify({ title: 'วัดความเร็ว', fight }), quality]);
  await page.goto(`${server}/index.html?stats=1#replay`);
  await page.waitForFunction(() => window.hexbound?.view.status === 'ready', null, { timeout: 60000 });
  const stretch = () => page.evaluate(([from, to]) => new Promise((done) => {
    const { clock } = window.hexbound;
    const gaps = [];
    let last = performance.now();
    clock.t = from;
    clock.playing = true;
    const step = (now) => {
      gaps.push(now - last);
      last = now;
      if (clock.t < to && clock.playing) return requestAnimationFrame(step);
      gaps.splice(0, 5);
      const sorted = gaps.toSorted((a, b) => a - b);
      done({ frames: gaps.length, mean: gaps.reduce((a, b) => a + b, 0) / gaps.length, median: sorted[sorted.length >> 1],
        worst: sorted[Math.floor(sorted.length * 0.99)] });
    };
    requestAnimationFrame(step);
  }), [FROM, TO]);
  await stretch();
  const m = await stretch();
  console.log(`${quality.padEnd(7)} mean ${m.mean.toFixed(1)} ms, median ${m.median.toFixed(1)} ms, 99th ${m.worst.toFixed(1)} ms (${m.frames} pictures at 1920x1080)`);
  if (quality === 'high') {
    console.log(`        ${await page.evaluate(() => {
      const gl = document.createElement('canvas').getContext('webgl2');
      return gl.getParameter(gl.getExtension('WEBGL_debug_renderer_info').UNMASKED_RENDERER_WEBGL);
    })}`);
  }
  await page.context().close();
}
await browser.close();
