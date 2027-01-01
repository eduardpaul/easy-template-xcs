# @easytemplate/wasm

**Generate Word documents (.docx) from templates in the browser. No Word, no server: the files never leave the page.**

```sh
npm install @easytemplate/wasm
```

```js
import { EasyTemplate } from '@easytemplate/wasm';

const engine = await EasyTemplate.load();
const bytes = await (await fetch('/templates/letter.docx')).arrayBuffer();
const template = engine.open(bytes);
const docx = template.process({ name: 'Ana Pérez', items: [{ price: 10 }, { price: 20 }] });
template.close();

const link = document.createElement('a');
link.href = URL.createObjectURL(new Blob([docx], { type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document' }));
link.download = 'letter.docx';
link.click();
```

The engine is [Easy.Template.XCS](https://github.com/eduardpaul/easy-template-xcs), a port of
[easy-template-x](https://github.com/alonrbar/easy-template-x), compiled to WebAssembly (.NET, `browser-wasm`). It also
runs under Node 22 or later, where `@easytemplate/node` is faster.

## API

The same as `@easytemplate/node`, without files:

```ts
const engine = await EasyTemplate.load({ frameworkUrl? });   // downloads and starts the engine, once
const doc = engine.open(bytes);             // a Uint8Array or ArrayBuffer
doc.tags(options?);                         // [{ name, rawText, disposition, placement, options }, ...]
doc.text(part?);                            // 'main' (default), 'headers' or 'footers'
doc.xml(part?);
doc.process(data, options?);                // the new .docx file, as a Uint8Array
doc.close();                                // or: using doc = engine.open(...)
```

`data` is an object or JSON text. Keys are tag names, and a list fills a loop or repeats table rows. Images, links and raw XML are objects with a
`_type`. The template syntax (loops, conditions, tag options, placeholder images) is described in the
[main README](https://github.com/eduardpaul/easy-template-xcs#plugins). The `source` of an image is a `Uint8Array`, an `ArrayBuffer` or
base64 text. Options are `delimiters`, `skipEmptyTags` and `maxXmlDepth`; a misspelled one is an error.

A failed call throws a `TemplateError` whose `code` is one of the `Status` values, the same in every binding.

## Serving the engine

The package carries the engine in `dist/_framework/` and loads it from there, next to its own module. A bundler that
moves modules does not move that folder: copy it to your public files and name it with
`EasyTemplate.load({ frameworkUrl: '/easytemplate/_framework/' })`. Serve `.wasm` files as `application/wasm`.

Calls are synchronous and run on the thread that loaded the engine. To keep a page responsive, load the package in a
module worker, as
[the web demo](https://github.com/eduardpaul/easy-template-xcs/tree/main/samples/packages/web) does.

MIT licensed.
