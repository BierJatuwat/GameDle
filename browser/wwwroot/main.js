// The trial page: shares the measurements out to the workers and keeps what came back, in the order asked.
const query = new URLSearchParams(location.search);
const number = (name, fallback) => Number(query.get(name)) || fallback;
const workers = number('workers', 1);
const builds = number('builds', 200);
const said = document.getElementById('said');
const trial = (window.trial = { done: 0, total: 0, memory: 0, loadMs: null, ms: null, lines: [], times: [], error: null });

const started = performance.now();
const files = await (await fetch('./data.json')).text();
let presets = 0;
let next = 0;
let ready = 0;
let began = 0;
const pending = [];

for (let n = 0; n < workers; n++) {
  const worker = new Worker('./worker.js', { type: 'module' });
  const give = () => {
    if (next >= trial.total) return;
    const index = next++;
    worker.postMessage({ index, build: Math.floor(index / presets), preset: index % presets });
  };
  worker.onmessage = ({ data }) => {
    if (data.error) {
      trial.error = data.error;
      said.textContent = data.error;
      return;
    }
    if (data.ready !== undefined) {
      presets = number('presets', data.ready);
      trial.total = builds * presets;
      if (++ready === workers) {
        trial.loadMs = performance.now() - started;
        began = performance.now();
        pending.forEach((start) => start());
      }
      return;
    }
    trial.lines[data.index] = data.line;
    trial.memory = Math.max(trial.memory, data.memory);
    trial.done++;
    // When each came in, for the speed of any stretch of the run.
    trial.times.push(Math.round(performance.now() - began));
    if (trial.done === trial.total) trial.ms = performance.now() - began;
    said.textContent = `${trial.done} / ${trial.total}\nโหลด ${Math.round(trial.loadMs)} ms\n`
      + `${(trial.done / ((performance.now() - began) / 1000)).toFixed(2)} ต่อวินาที\n`
      + `หน่วยความจำสูงสุด ${(trial.memory / 1048576).toFixed(0)} MB ต่อ worker`;
    give();
  };
  pending.push(give);
  worker.postMessage({ files, seed: 1 });
}
