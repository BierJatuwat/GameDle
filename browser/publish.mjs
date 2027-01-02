// Builds the part of the web that lets a teammate's browser help a running search, and puts it where the web
// serves it. It needs the wasm-tools workload (dotnet workload install wasm-tools). Usage: node browser/publish.mjs
import { execFileSync } from 'node:child_process';
import { cpSync, mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
execFileSync('dotnet', ['publish', 'browser', '-c', 'Release'], { cwd: root, stdio: 'inherit' });

const built = join(root, 'browser', 'bin', 'Release', 'net10.0', 'publish', 'wwwroot');
const served = join(root, 'src', 'IdleRpg.Web', 'wwwroot', 'browser-helper');
rmSync(served, { recursive: true, force: true });
mkdirSync(served, { recursive: true });
// The compressed copies the publish makes are left out: the web sends the files as they are.
cpSync(join(built, '_framework'), join(served, '_framework'), {
  recursive: true, filter: (from) => !from.endsWith('.br') && !from.endsWith('.gz'),
});
cpSync(join(built, 'helper-worker.js'), join(served, 'helper-worker.js'));
// Stamped with the version of the code as an ordinary build has it: trimming gives the browser's copy another.
const code = execFileSync('dotnet', ['run', '-c', 'Release', '--project', 'src/IdleRpg.Sim', '--', 'version'],
  { cwd: root, encoding: 'utf8' }).trim().split(/\r?\n/).at(-1);
writeFileSync(join(served, 'version.json'), JSON.stringify({ code }));
console.log(`Put the helper in ${served}.`);
