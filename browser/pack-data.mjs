// Puts the game data of a folder into one file a page can fetch. Usage: node browser/pack-data.mjs <data> <out>
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, relative } from 'node:path';

const [from, out] = process.argv.slice(2);
const files = {};
for (const entry of readdirSync(from, { recursive: true, withFileTypes: true })) {
  if (!entry.isFile()) continue;
  const path = join(entry.parentPath, entry.name);
  files[relative(from, path).replaceAll('\\', '/')] = readFileSync(path, 'utf8');
}
writeFileSync(join(out, 'data.json'), JSON.stringify(files));
