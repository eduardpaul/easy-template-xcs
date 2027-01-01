// Fills a template with the published @easytemplate/wasm package, in a Web Worker (worker.js), and checks the result.
// Served by serve.mjs, which serves the repository so the page can fetch the template and the image.
const log = document.getElementById('log');
const failures = [];
const lines = [];
const print = (line) => {
  lines.push(line);
  log.textContent = lines.join('\n');
};
const check = (condition, what) => {
  print(`${condition ? 'ok   ' : 'FAIL '} ${what}`);
  if (!condition) failures.push(what);
};
const fetchBytes = async (path) => {
  const response = await fetch(path);
  if (!response.ok) throw new Error(`${path}: HTTP ${response.status}`);
  return new Uint8Array(await response.arrayBuffer());
};
const link = (bytes, name, type) => {
  const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob([bytes], { type }));
  a.download = name;
  a.textContent = `Download ${name}`;
  document.getElementById('links').append(a);
};

const worker = new Worker(new URL('./worker.js', import.meta.url), { type: 'module' });
const fill = (template, data) =>
  new Promise((resolve, reject) => {
    worker.onmessage = ({ data: result }) => (result.error ? reject(new Error(result.error)) : resolve(result));
    worker.onerror = (event) => reject(new Error(event.message || 'the worker failed to start'));
    worker.postMessage({ template, data });
  });

async function run() {
  const fixtures = '/tests/fixtures';
  const started = performance.now();

  // A loop.
  const loop = await fill(await fetchBytes(`${fixtures}/files/loop - simple.docx`), { loop_prop: [{ simple_prop: 'first' }, { simple_prop: 'second' }] });
  print(`@easytemplate/wasm ${loop.version}: started, and filled a template, in ${Math.round(performance.now() - started)} ms`);
  check(loop.text === 'first!second!', 'a loop is filled');

  // An image.
  const source = await fetchBytes(`${fixtures}/res/panda1.jpg`);
  const image = { _type: 'image', source, format: 'image/jpeg', width: 200, height: 120 };
  const placed = await fill(await fetchBytes(`${fixtures}/files/simple.docx`), { simple_prop: image });
  check(placed.xml.includes('<w:drawing>'), 'an image is placed');
  check(placed.tags === 0, 'no tag is left in demo.docx');
  link(placed.docx, 'demo.docx', 'application/vnd.openxmlformats-officedocument.wordprocessingml.document');
}

try {
  await run();
} catch (error) {
  failures.push(String(error));
  print(`FAIL  ${error?.stack ?? error}`);
}
worker.terminate();
print(failures.length === 0 ? 'all checks passed' : `${failures.length} checks failed`);
// serve.mjs --check waits for this.
if (new URLSearchParams(location.search).has('check')) {
  await fetch('/results', { method: 'POST', body: JSON.stringify({ lines, failures, userAgent: navigator.userAgent }) });
}
