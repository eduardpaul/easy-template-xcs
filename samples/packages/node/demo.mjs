// Fills a template with the published @easytemplate/node package from npm, and checks the result.
//
//   npm install && node demo.mjs
//
// Writes out/demo.docx, and exits with 1 when anything is not as expected.
import { mkdirSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { EasyTemplate } from '@easytemplate/node';

const here = dirname(fileURLToPath(import.meta.url));
const fixtures = join(here, '..', '..', '..', 'tests', 'fixtures');
const out = join(here, 'out');
let failures = 0;
const check = (condition, what) => {
  console.log(`${condition ? 'ok   ' : 'FAIL '} ${what}`);
  failures += condition ? 0 : 1;
};

mkdirSync(out, { recursive: true });
const engine = await EasyTemplate.load();
console.log('@easytemplate/node', engine.version);

// A loop.
{
  using template = engine.open(join(fixtures, 'files', 'loop - simple.docx'));
  using filled = engine.open(template.process({ loop_prop: [{ simple_prop: 'first' }, { simple_prop: 'second' }] }));
  check(filled.text() === 'first!second!', 'a loop is filled');
}

// An image, into a file.
{
  using template = engine.open(join(fixtures, 'files', 'simple.docx'));
  const source = readFileSync(join(fixtures, 'res', 'panda1.jpg'));
  template.processFile(join(out, 'demo.docx'), { simple_prop: { _type: 'image', source, format: 'image/jpeg', width: 200, height: 120 } });
  using filled = engine.open(join(out, 'demo.docx'));
  check(filled.xml().includes('<w:drawing>'), 'an image is placed');
  check(filled.tags().length === 0, 'no tag is left in out/demo.docx');
}

console.log(failures === 0 ? 'all checks passed' : `${failures} checks failed`);
process.exit(failures === 0 ? 0 : 1);
