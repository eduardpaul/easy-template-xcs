// Times the builds other languages use, end to end: the native library under Node, or the WebAssembly build.
//
//   dotnet run -c Release -f net11.0 --project benchmarks/Easy.Template.XCS.Benchmarks -- dump <dir>
//   node benchmarks/Easy.Template.XCS.Benchmarks/bindings.mjs native|wasm <dir> [scenario,scenario.size] [build]
//
// build is another library file, or another _framework folder, to compare with; default is this repository's own.

import { readFileSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const [target, directory, names, build] = process.argv.slice(2);
if (!['native', 'wasm'].includes(target) || !directory) {
  console.error('usage: bindings.mjs native|wasm <dump directory> [scenario,scenario.size] [build]');
  process.exit(2);
}

const started = performance.now();
let engine;
if (target === 'native') {
  const { EasyTemplate } = await import('../../bindings/node/src/index.ts');
  engine = EasyTemplate.load(build ? { libraryPath: resolve(build) } : {});
} else {
  const { EasyTemplate } = await import('../../bindings/wasm/src/index.ts');
  const framework = build ? resolve(build) : fileURLToPath(new URL('../../artifacts/wasm/_framework', import.meta.url));
  engine = await EasyTemplate.load({ frameworkUrl: pathToFileURL(framework + '/') });
}
console.log(`${target} ${engine.version}, loaded in ${(performance.now() - started).toFixed(0)} ms`);

const operations = {
  Process: (document, data) => document.process(data),
  ParseTags: (document) => document.tags(),
  GetText: (document) => document.text(),
  GetXml: (document) => document.xml(),
};

const wanted = names ? names.split(',') : undefined;
const files = readdirSync(directory)
  .filter((file) => file.endsWith('.docx'))
  .map((file) => ({ file, parts: file.split('.') }))
  .filter(({ parts }) => !wanted || wanted.includes(parts[0]) || wanted.includes(`${parts[0]}.${parts[1]}`))
  .sort((a, b) => a.parts[0].localeCompare(b.parts[0]) || a.parts[1] - b.parts[1]);

console.log(`${'scenario'.padEnd(28)}${'size'.padStart(8)}${'median ms'.padStart(12)}${'runs'.padStart(6)}`);
for (const { file, parts: [name, size, operation] } of files) {
  const template = readFileSync(join(directory, file));
  const data = readFileSync(join(directory, file.replace(/\.docx$/, '.json')), 'utf8');
  const run = () => {
    const document = engine.open(template);
    try {
      operations[operation](document, data);
    } finally {
      document.close();
    }
  };

  run();
  const times = [];
  const end = performance.now() + 1000;
  while (times.length < 3 || (performance.now() < end && times.length < 200)) {
    const start = performance.now();
    run();
    times.push(performance.now() - start);
  }
  times.sort((a, b) => a - b);
  console.log(`${name.padEnd(28)}${size.padStart(8)}${times[times.length >> 1].toFixed(2).padStart(12)}${String(times.length).padStart(6)}`);
}
console.log(`peak memory of the process: ${(process.resourceUsage().maxRSS / 1024).toFixed(0)} MB`);
process.exit(0);
