// Measures the trial page in a Chrome or Edge of its own, started as a person starts it and read over the plain
// debugging protocol: an automation library keeps background tabs from being slowed or even hidden. Needs a published trial, served.
//
//   node browser/measure.mjs run    <url> <workers> <builds> <native.txt>
//   node browser/measure.mjs hidden <url> <workers> [minutes hidden]
import { execFileSync, spawn } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const [mode, url, workers, third, native] = process.argv.slice(2);
const exe = process.env.BROWSER_EXE ?? 'C:/Program Files/Google/Chrome/Application/chrome.exe';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const profile = mkdtempSync(join(tmpdir(), 'trial-'));
const port = 9333;
const chrome = spawn(exe, [`--user-data-dir=${profile}`, `--remote-debugging-port=${port}`, '--no-first-run',
  '--no-default-browser-check', 'about:blank'], { stdio: 'ignore' });

// The memory of the browser's own processes, the largest of them being the page with its workers.
function largestProcessMb() {
  const script = `(Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*${profile.split(/[\\/]/).pop()}*' -and $_.CommandLine -like '*--type=renderer*' } | Measure-Object WorkingSetSize -Maximum).Maximum`;
  return Math.round(Number(execFileSync('powershell', ['-NoProfile', '-Command', script]).toString().trim()) / 1048576);
}

async function attach() {
  const at = `http://127.0.0.1:${port}/json`;
  let target;
  for (let i = 0; i < 40 && !target; i++) {
    target = await fetch(`${at}/list`).then((r) => r.json()).then((all) => all.find((t) => t.type === 'page' && t.url.startsWith('about:blank')))
      .catch(() => undefined);
    if (!target) await sleep(250);
  }
  const socket = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((resolve, reject) => { socket.onopen = resolve; socket.onerror = reject; });
  const waiting = new Map();
  let id = 0;
  let broke;
  socket.onmessage = ({ data }) => {
    const message = JSON.parse(data);
    if (message.method === 'Runtime.exceptionThrown') broke = message.params.exceptionDetails.exception?.description ?? 'page error';
    waiting.get(message.id)?.(message);
    waiting.delete(message.id);
  };
  const send = (method, params = {}) => new Promise((resolve) => {
    waiting.set(++id, resolve);
    socket.send(JSON.stringify({ id, method, params }));
  });
  await send('Runtime.enable');
  return {
    open: (address) => send('Page.navigate', { url: address }),
    value: async (expression) => {
      if (broke) throw new Error(broke);
      const { result } = await send('Runtime.evaluate', { expression, returnByValue: true });
      return result?.result?.value;
    },
    newTab: () => fetch(`${at}/new?about:blank`, { method: 'PUT' }),
  };
}

try {
  const page = await attach();
  const builds = mode === 'run' ? Number(third) : 100000;
  await page.open(`${url}?workers=${workers}&builds=${builds}`);
  await sleep(1000);
  const read = () => page.value(`window.trial && ({ done: window.trial.done, total: window.trial.total, error: window.trial.error,
    loadMs: window.trial.loadMs, ms: window.trial.ms, memory: window.trial.memory, visible: document.visibilityState })`);

  if (mode === 'run') {
    let state;
    do {
      await sleep(3000);
      state = await read();
      if (state?.error) throw new Error(state.error);
    } while (!state || state.ms === null);
    const lines = await page.value('window.trial.lines');
    const expected = readFileSync(native, 'utf8').split(/\r?\n/).filter(Boolean);
    const differ = expected.filter((line, i) => lines[i] !== line).length;
    console.log(JSON.stringify({ workers: Number(workers), measurements: lines.length, expected: expected.length, differ,
      seconds: +(state.ms / 1000).toFixed(1), loadMs: Math.round(state.loadMs),
      wasmMbPerWorker: Math.round(state.memory / 1048576), processMb: largestProcessMb() }));
  } else {
    const minutes = Number(third) || 10;
    // Done per second between two moments of the run, from the page's own record of when each came in.
    const rate = (from, to) => page.value(`window.trial.times.filter((t) => t >= ${from} && t < ${to}).length / ${(to - from) / 1000}`);
    const now = () => page.value('window.trial.times.at(-1) ?? 0');
    while ((await read())?.loadMs == null) await sleep(1000);
    await sleep(20000);
    const warm = await now();
    await sleep(180000);
    const front = await now();
    await page.newTab();
    await sleep(2000);
    const hiddenFrom = (await read()).visible;
    if (hiddenFrom !== 'hidden') throw new Error('the trial tab is still in front: nothing to measure');
    const marks = [];
    for (let m = 0; m < minutes; m++) {
      await sleep(60000);
      marks.push((await read()).done);
    }
    const still = (await read()).visible;
    const after = await now();
    const state = await read();
    if (state.error) throw new Error(state.error);
    const before = await rate(warm, front);
    const hidden = await rate(front + 5000, after);
    const perMinute = [];
    for (let m = 0; m < minutes; m++) perMinute.push(+(await rate(front + m * 60000, front + (m + 1) * 60000)).toFixed(2));
    console.log(JSON.stringify({ workers: Number(workers), visibility: [hiddenFrom, still], before: +before.toFixed(2),
      hidden: +hidden.toFixed(2), slowerBy: +((1 - hidden / before) * 100).toFixed(1), perMinute, done: marks,
      wasmMbPerWorker: Math.round(state.memory / 1048576), processMb: largestProcessMb() }));
  }
} finally {
  // Only the browser started here, with everything it started.
  execFileSync('taskkill', ['/T', '/F', '/PID', String(chrome.pid)], { stdio: 'ignore' });
  await sleep(1500);
  rmSync(profile, { recursive: true, force: true, maxRetries: 5 });
}
