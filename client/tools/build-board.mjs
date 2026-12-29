// Builds the 3D board on its own into wwwroot/play/board.js, for pages that are not Angular. Run after
// `ng build`, which empties the folder and puts the models, themes and data there.
//   node tools/build-board.mjs [--watch]
import { build, context } from 'esbuild';
import { rmSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('..', import.meta.url));
const out = fileURLToPath(new URL('../../src/IdleRpg.Web/wwwroot/play/', import.meta.url));

const options = {
  absWorkingDir: root,
  entryPoints: { board: 'src/ui/board.ts' },
  outdir: out,
  bundle: true, splitting: true, format: 'esm', target: 'es2022', minify: true, metafile: true,
  // Only the first file has a fixed name; the page asks the server each time whether it has changed.
  chunkNames: 'board-parts/[name]-[hash]',
  logLevel: 'warning',
};

if (process.argv.includes('--watch')) {
  await (await context(options)).watch();
  console.log('watching src/ for the board');
} else {
  rmSync(new URL('board-parts/', `file:///${out.replace(/\\/g, '/').replace(/^\//, '')}`), { recursive: true, force: true });
  const { metafile } = await build(options);
  const angular = Object.keys(metafile.inputs).filter((file) => file.includes('@angular/') || file.startsWith('src/app/'));
  if (angular.length > 0) throw new Error(`the board must not need Angular: ${angular[0]}`);
  const first = metafile.outputs[Object.keys(metafile.outputs).find((file) => file.endsWith('/board.js'))];
  console.log(`board.js ${Math.round(first.bytes / 1024)} KB, ${Object.keys(metafile.outputs).length - 1} parts`);
}
