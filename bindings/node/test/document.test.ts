import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { pathToFileURL } from 'node:url';

import { ABI_VERSION, EasyTemplate, Status, TemplateError, type TemplateDocument } from '../src/index.ts';
import { resource, tempDirectory, template } from './helpers.ts';

const temp = tempDirectory();
const engine = EasyTemplate.load();
const open = (name: string): TemplateDocument => engine.open(template(name));

test('the library reports its version', () => {
  assert.match(engine.version, /^\d+\.\d+\.\d+/);
  assert.equal(ABI_VERSION, 1);
});

test('a template is opened from a path, a URL or bytes and its tags are listed', () => {
  const path = template('simple.docx');
  const bytes = readFileSync(path);
  for (const source of [path, pathToFileURL(path), bytes, new Uint8Array(bytes).buffer]) {
    using one = engine.open(source);
    assert.deepEqual(one.tags().map((tag) => tag.name), ['simple_prop']);
  }

  using doc = open('loop - simple.docx');
  assert.deepEqual(
    doc.tags().map((tag) => [tag.name, tag.disposition, tag.placement, tag.rawText]),
    [
      ['loop_prop', 'open', 'textNode', '{#loop_prop}'],
      ['simple_prop', 'selfClosed', 'textNode', '{simple_prop}'],
      ['loop_prop', 'close', 'textNode', '{/loop_prop}'],
    ],
  );
});

test('tag options are parsed', () => {
  using doc = open('loop - table - loopOver.docx');
  const open_ = doc.tags().find((tag) => tag.disposition === 'open' && tag.options !== null);
  assert.ok(open_?.options?.loopOver);
});

test('text, loops and headers are filled, and the template stays as it was', () => {
  using doc = open('loop - simple.docx');
  const bytes = doc.process({ loop_prop: [{ simple_prop: 'first ñ €' }, { simple_prop: 2 }] });
  assert.equal(String.fromCharCode(...bytes.subarray(0, 2)), 'PK');

  using filled = engine.open(bytes);
  assert.equal(filled.text(), 'first ñ €!2!');
  assert.deepEqual(filled.tags(), []);
  assert.equal(doc.text(), '{#loop_prop}{simple_prop}!{/loop_prop}');

  using letter = open('header and footer.docx');
  using page = engine.open(letter.process({ 'my body': 'body', 'my header': 'top', 'my footer': 'bottom' }));
  assert.match(page.text('headers'), /top/);
  assert.match(page.text('footers'), /bottom/);
  assert.match(page.xml(), /^<w:document/);
  assert.match(page.xml('headers'), /^<w:hdr/);
});

test('data can be JSON text, and no data empties the tags', () => {
  using doc = open('simple.docx');
  using a = engine.open(doc.process('{"simple_prop":"from text"}'));
  assert.equal(a.text(), 'from text');
  using b = engine.open(doc.process({}));
  assert.equal(b.text().trim(), '');
  using c = engine.open(doc.process({}, { skipEmptyTags: true }));
  assert.equal(c.text(), '{simple_prop}');
});

test('delimiters can be changed', () => {
  using doc = open('custom delimiters.docx');
  const options = { delimiters: { tagStart: '{{', tagEnd: '}}' } };
  const tags = doc.tags(options);
  assert.ok(tags.length > 0 && tags.every((tag) => tag.rawText.startsWith('{{')));
  using filled = engine.open(doc.process(Object.fromEntries(tags.map((tag) => [tag.name, 'changed'])), options));
  assert.match(filled.text(), /changed/);
});

test('images are given as bytes or base64, links and raw XML as objects', () => {
  const panda = resource('panda1.jpg');
  const image = { _type: 'image', format: 'image/jpeg', width: 100, height: 50 } as const;
  using doc = open('simple.docx');
  const sources = [panda, new Uint8Array(panda).buffer, Buffer.from(panda).toString('base64')];
  const sizes = sources.map((source) => {
    const bytes = doc.process({ simple_prop: { ...image, source } });
    using filled = engine.open(bytes);
    assert.match(filled.xml(), /<w:drawing>/);
    return bytes.length;
  });
  assert.ok(sizes[0]! > panda.length / 2);
  assert.ok(sizes.every((size) => size === sizes[0]), sizes.join(', '));

  using linked = engine.open(doc.process({ simple_prop: { _type: 'link', text: 'Home', target: 'https://example.com/' } }));
  assert.match(linked.xml(), /<w:hyperlink/);
  assert.equal(linked.text(), 'Home');

  const xml = '<w:r xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:t>raw</w:t></w:r>';
  using raw = engine.open(doc.process({ simple_prop: { _type: 'rawXml', xml: [xml, xml] } }));
  assert.match(raw.text(), /rawraw/);
});

test('a template is filled into a file, and a failure writes nothing', () => {
  using doc = open('simple.docx');
  const path = join(temp, 'salida ñ.docx');
  doc.processFile(path, { simple_prop: 'on disk' });
  using saved = engine.open(path);
  assert.equal(saved.text(), 'on disk');

  const url = pathToFileURL(join(temp, 'url.docx'));
  doc.processFile(url, { simple_prop: 'x' });
  assert.ok(existsSync(url));

  const never = join(temp, 'never.docx');
  assert.throws(() => doc.processFile(never, '{'), { name: 'TemplateError', code: Status.invalidArgument });
  assert.ok(!existsSync(never));
  assert.throws(() => doc.processFile(join(temp, 'no', 'folder.docx'), {}), { name: 'TemplateError', code: Status.io });
});

test('a second library is refused; the same one is not', () => {
  assert.equal(EasyTemplate.load(), engine);
  assert.equal(EasyTemplate.load({ libraryPath: engine.libraryPath }), engine);
  assert.throws(() => EasyTemplate.load({ libraryPath: join(temp, 'another.so') }), { code: Status.invalidOperation });
});

test('failures are TemplateErrors with the status of the library', () => {
  const failsWith = (code: number, action: () => unknown, message?: RegExp): void => {
    assert.throws(action, (error: unknown) => error instanceof TemplateError && error.code === code && (message?.test(error.message) ?? true));
  };
  failsWith(Status.invalidFormat, () => engine.open(new Uint8Array([1, 2, 3, 4])));
  failsWith(Status.invalidArgument, () => engine.open(42 as never));
  failsWith(Status.io, () => engine.open(join(temp, 'nope.docx')));

  using doc = open('loop - simple.docx');
  failsWith(Status.invalidArgument, () => doc.process('{ not json'));
  failsWith(Status.invalidArgument, () => doc.process(['no'] as never), /tag names/);
  failsWith(Status.invalidArgument, () => doc.process({ loop_prop: 1n as never }), /cannot be written as JSON/);
  failsWith(Status.invalidArgument, () => doc.process({}, { skipEmptyTag: true } as never), /skipEmptyTag/);
  failsWith(Status.invalidArgument, () => doc.text('nope' as never));
  failsWith(Status.templateSyntax, () => doc.process({}, { delimiters: { containerTagClose: '@' } }), /loop_prop/);
  failsWith(Status.templateData, () => doc.process({ loop_prop: [{ simple_prop: { _type: 'nope' } }] }));
});

test('a closed document refuses to work, and closing twice is harmless', () => {
  const doc = open('simple.docx');
  assert.equal(doc.closed, false);
  doc.close();
  doc.close();
  assert.equal(doc.closed, true);
  assert.throws(() => doc.tags(), { name: 'TemplateError', code: Status.invalidHandle });
});
