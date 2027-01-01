// The main scenarios of the Node tests, in a real browser, against the compiled package (dist/), which loads the
// WebAssembly build from dist/_framework over HTTP as an application would: on the page, then in a Web Worker.
// scripts/browser-test.mjs opens this page twice, with and without cross-origin isolation. Results go to the page
// and are posted to the server that the script runs.
import { ABI_VERSION, EasyTemplate, Status, TemplateError } from '../../dist/index.js';

const results = [];
const notes = [];

function assert(condition, message) {
  if (!condition) {
    throw new Error(`assertion failed: ${message}`);
  }
}

function equal(actual, expected) {
  assert(actual === expected, `${JSON.stringify(expected)} was expected, got ${JSON.stringify(actual)}`);
}

function throwsWith(code, action) {
  try {
    action();
  } catch (error) {
    assert(error instanceof TemplateError, `a TemplateError was expected, got ${error}`);
    assert(error.code === code, `status ${code} was expected, got ${error.code} (${error.message})`);
    return;
  }
  throw new Error(`a failure with status ${code} was expected`);
}

async function test(name, body) {
  try {
    await body();
    results.push({ name, ok: true });
  } catch (error) {
    results.push({ name, ok: false, error: String(error?.stack ?? error) });
  }
}

async function bytesOf(url) {
  const response = await fetch(url);
  assert(response.ok, `${url}: ${response.status}`);
  return new Uint8Array(await response.arrayBuffer());
}

async function picture(width, height) {
  const canvas = new OffscreenCanvas(width, height);
  const context = canvas.getContext('2d');
  context.fillStyle = '#0055aa';
  context.fillRect(0, 0, width, height);
  return new Uint8Array(await (await canvas.convertToBlob({ type: 'image/png' })).arrayBuffer());
}

/** Fills the template and returns the text of the result. */
function fill(engine, template, data, options) {
  const doc = engine.open(template);
  try {
    const filled = engine.open(doc.process(data, options));
    try {
      return filled.text();
    } finally {
      filled.close();
    }
  } finally {
    doc.close();
  }
}

let engine;
let simple;
let loop;
const started = performance.now();
await test('the engine loads over HTTP', async () => {
  engine = await EasyTemplate.load();
  equal(ABI_VERSION, 1);
  assert(/^\d+\.\d+\.\d+/.test(engine.version), engine.version);
  simple = await bytesOf('/fixtures/files/simple.docx');
  loop = await bytesOf('/fixtures/files/loop%20-%20simple.docx');
});
const loadMilliseconds = Math.round(performance.now() - started);

if (engine && loop) {
  await test('tags are listed', () => {
    const doc = engine.open(loop);
    equal(doc.tags().map((tag) => tag.name).join(), 'loop_prop,simple_prop,loop_prop');
    doc.close();
    throwsWith(Status.invalidHandle, () => doc.tags());
  });

  await test('text and loops are filled', () => {
    const begin = performance.now();
    equal(fill(engine, loop, { loop_prop: [{ simple_prop: 'first ñ €' }, { simple_prop: 2 }] }), 'first ñ €!2!');
    notes.push(`a small template was filled in ${Math.round(performance.now() - begin)} ms`);
  });

  await test('a picture drawn on the page goes into the document', async () => {
    const doc = engine.open(simple);
    const source = await picture(64, 32);
    const filled = engine.open(doc.process({ simple_prop: { _type: 'image', source, format: 'image/png', width: 64, height: 32 } }));
    assert(filled.xml().includes('<w:drawing>'), 'the document has the picture');
    filled.close();
    doc.close();
  });

  await test('failures carry their status', () => {
    throwsWith(Status.invalidFormat, () => engine.open(new Uint8Array([1, 2, 3])));
    throwsWith(Status.templateSyntax, () => fill(engine, loop, {}, { delimiters: { containerTagClose: '@' } }));
    throwsWith(Status.templateData, () => fill(engine, simple, { simple_prop: { _type: 'nope' } }));
  });

  await test('the package works in a Web Worker', async () => {
    const worker = new Worker(new URL('./worker.js', import.meta.url), { type: 'module' });
    try {
      const text = await new Promise((resolve, reject) => {
        worker.onmessage = ({ data }) => (data.error ? reject(new Error(data.error)) : resolve(data.text));
        worker.onerror = (event) => reject(new Error(event.message || 'the worker failed to start'));
        worker.postMessage({ template: simple, data: { simple_prop: 'from a worker' } });
      });
      equal(text, 'from a worker');
    } finally {
      worker.terminate();
    }
  });
}

document.getElementById('log').textContent = results.map((result) => `${result.ok ? 'ok  ' : 'FAIL'} ${result.name}${result.ok ? '' : `\n${result.error}`}`).join('\n');
await fetch('/results', {
  method: 'POST',
  body: JSON.stringify({ userAgent: navigator.userAgent, isolated: globalThis.crossOriginIsolated, loadMilliseconds, notes, results }),
});
