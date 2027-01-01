// The FinalizationRegistry safety net: a document that is never closed has its handle closed after garbage
// collection. Runs in a child process with --expose-gc, and checks the handle through the C API itself.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { join } from 'node:path';
import { test } from 'node:test';
import { pathToFileURL } from 'node:url';

import { packageRoot, template } from './helpers.ts';

test('a forgotten document is closed after garbage collection; a document in use is not', () => {
  const code = `
import koffi from 'koffi';
import { setTimeout as delay } from 'node:timers/promises';
import { EasyTemplate } from ${JSON.stringify(pathToFileURL(join(packageRoot, 'src', 'index.ts')).href)};

const engine = EasyTemplate.load();
const lib = koffi.load(engine.libraryPath);
const tags = lib.func('int32_t easytemplate_document_tags(intptr_t document, const char *options, _Out_ void **json)');
const free = lib.func('void easytemplate_free(void *pointer)');
const state = (handle) => { const json = [null]; const status = tags(handle, null, json); free(json[0]); return status === 0 ? 'open' : status; };

const open = () => engine.open(${JSON.stringify(template('simple.docx'))});
function forget() { return open().handle; }
const kept = open();
const forgotten = forget();
let forgottenState = state(forgotten);
for (let i = 0; i < 100 && forgottenState === 'open'; i++) { gc(); await delay(10); forgottenState = state(forgotten); }
console.log(JSON.stringify({ forgotten: forgottenState, kept: state(kept.handle) }));
kept.close();
`;
  const result = spawnSync(process.execPath, ['--expose-gc', '--input-type=module', '-e', code], { encoding: 'utf8', cwd: packageRoot });
  assert.equal(result.status, 0, result.stderr);
  assert.deepEqual(JSON.parse(result.stdout), { forgotten: -2, kept: 'open' });
});
