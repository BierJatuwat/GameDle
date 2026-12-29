// Records real fights from a running web server into test/fixtures, for the tests of replay/.
//   dotnet run --project src/IdleRpg.Web      (from the repository root)
//   node tools/record-fixtures.mjs            (from client/)
import { writeFileSync } from 'node:fs';

const server = process.argv[2] ?? 'http://localhost:5228';
const post = async (path, body) => {
  const response = await fetch(server + path, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${path}: ${await response.text()}`);
  return response.json();
};

const { presets } = await (await fetch(server + '/api/presets')).json();
const builds = await (await fetch(server + '/api/test-builds')).json();
const wanted = new Set([
  'spawn', 'move', 'jump', 'mobility', 'damage', 'heal', 'shieldGain', 'shieldBreak', 'statusApply',
  'statusExpire', 'castStart', 'cast', 'castInterrupted', 'areaCreate', 'areaExpire', 'death',
]);

const fights = [];

// No test build has a shield or a way to move, so two builds of the page's own add them.
const custom = [
  { id: 'fixture-charge', classes: ['Fighter', 'Fighter', 'Fighter'], skills: { 'shield-bash': 3, charge: 3 } },
  { id: 'fixture-step', classes: ['Sorcerer', 'Sorcerer', 'Sorcerer'], skills: { shield: 3, 'misty-step': 3 } },
];
for (const { id, classes, skills } of custom) {
  for (const preset of presets) {
    const request = {
      stage: 20, preset: preset.id, seed: 7,
      custom: {
        name: id, classHistory: classes, loadout: Object.keys(skills),
        skills: Object.entries(skills).map(([skill, level]) => ({ skill, level })),
      },
    };
    const fight = await post('/api/battle', request);
    const types = new Set(fight.events.map((e) => e.type).filter((t) => wanted.has(t)));
    fights.push({ request, fight, types });
  }
}

// Greedy: keep the fight that adds most event types not seen yet, until none adds any.
const seen = new Set();
for (const build of builds) {
  for (const preset of presets) {
    for (const stage of [1, 20]) {
      const request = { build: build.id, stage, preset: preset.id, seed: 7 };
      const fight = await post('/api/battle', request);
      const types = new Set(fight.events.map((e) => e.type).filter((t) => wanted.has(t)));
      fights.push({ request, fight, types });
    }
  }
}

const picked = [];
while (picked.length < 8) {
  const gain = (f) => [...f.types].filter((t) => !seen.has(t)).length;
  const best = fights
    .filter((f) => !picked.includes(f))
    .sort((a, b) => gain(b) - gain(a) || a.fight.events.length - b.fight.events.length)[0];
  if (!best || (gain(best) === 0 && picked.length >= 3)) break;
  picked.push(best);
  best.types.forEach((t) => seen.add(t));
}

picked.forEach((p, i) =>
  writeFileSync(new URL(`../test/fixtures/fight-${i + 1}.json`, import.meta.url),
    JSON.stringify({ request: p.request, events: p.fight.events }) + '\n'));
console.log(`recorded ${picked.length} fights; event types not seen:`, [...wanted].filter((t) => !seen.has(t)));
