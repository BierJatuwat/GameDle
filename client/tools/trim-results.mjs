// Cuts a results.json of a search run down to the few lines the dashboard's test reads. Numbers are kept as
// they are. node tools/trim-results.mjs <results.json> <out.json>
import { readFileSync, writeFileSync } from 'node:fs';

const [from, to] = process.argv.slice(2);
const all = JSON.parse(readFileSync(from, 'utf8'));
const lines = all.lines.slice(0, 4);
const kept = (x) => lines.includes(x.line);

const champions = all.champions.filter(kept);
const companions = [...new Set(['none', ...champions.map((c) => c.companion)])];
const boards = all.boards.filter((b) => companions.includes(b.companion))
  .map((b) => ({ ...b, entries: b.entries.filter(kept) }));
// Places are renumbered in the order the simulator gave them, since some lines are left out.
const renumber = (entries) => {
  for (const key of ['rank', 'rankMin', 'rankMax']) {
    entries.filter((e) => e[key]).sort((a, b) => a[key] - b[key]).forEach((e, i) => { e[key] = i + 1; });
  }
  return entries;
};
const overall = all.overall.map((b) => ({ ...b, entries: renumber(b.entries.filter(kept)) }));
boards.forEach((b) => renumber(b.entries));
const named = new Set([...boards, ...overall].flatMap((b) => b.entries).concat(champions).map((e) => e.build));

writeFileSync(to, `${JSON.stringify({
  ...all,
  lines,
  companions,
  boards,
  overall,
  champions,
  builds: all.builds.filter((b) => named.has(b.name)),
  cross: all.cross.filter((c) => named.has(c.build)),
  profiles: all.profiles.filter((c) => named.has(c.build)),
  gains: all.gains.filter(kept),
  uses: all.uses.filter((u) => !u.line || lines.includes(u.line)),
}, null, 1)}\n`);
