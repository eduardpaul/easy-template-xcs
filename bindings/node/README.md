# @easytemplate/node

**Generate Word documents (.docx) from templates in Node.js. No Word, no .NET, nothing to compile.**

```sh
npm install @easytemplate/node
```

```js
import { readFileSync } from 'node:fs';
import { EasyTemplate } from '@easytemplate/node';

const engine = await EasyTemplate.load();
const template = engine.open('invoice.docx');
try {
  template.processFile('invoice-042.docx', {
    client: 'Ana Pérez',
    items: [{ name: 'Pen', price: 2 }, { name: 'Ink', price: 7.5 }],
    logo: { _type: 'image', source: readFileSync('logo.png'), format: 'image/png', width: 120, height: 40 },
    site: { _type: 'link', text: 'Our site', target: 'https://example.com' },
  });
} finally {
  template.close();
}
```

The engine is [Easy.Template.XCS](https://github.com/eduardpaul/easy-template-xcs), a port of
[easy-template-x](https://github.com/alonrbar/easy-template-x), as a prebuilt native library (.NET Native AOT) that is
installed with the package and called through [koffi](https://koffi.dev). Builds exist for Windows, macOS and Linux
(glibc 2.28 or later), x64 and arm64. Node 22 or later; the package is an ES module with TypeScript declarations.

## API

```ts
const engine = await EasyTemplate.load();   // loads the library once; later calls return the same instance
engine.version;                             // version of the engine

const doc = engine.open(source);            // a path, a file: URL, or the bytes of a .docx file
doc.tags(options?);                         // [{ name, rawText, disposition, placement, options }, ...]
doc.text(part?);                            // 'main' (default), 'headers' or 'footers'
doc.xml(part?);                             // the XML of the body, or of the first header or footer
doc.process(data, options?);                // the new .docx file, as a Uint8Array
doc.processFile(path, data, options?);      // ... into a file; nothing is written when it fails
doc.close();                                // or: using doc = engine.open(...)
```

`load()` returns the instance directly here and a promise in `@easytemplate/wasm`; with `await`, the same code runs on
both. A document never changes, so one template can be filled any number of times. Calls are synchronous; a server
that fills very large templates can make them in a worker thread of its own.

`data` is an object or JSON text. Keys are tag names, and a list fills a loop or repeats table rows. Images, links and raw XML are objects with a
`_type`. The template syntax (loops, conditions, tag options, placeholder images) is described in the
[main README](https://github.com/eduardpaul/easy-template-xcs#plugins). The `source` of an image is a `Uint8Array`, a `Buffer`, an
`ArrayBuffer` or base64 text.

Options, all of them optional:

```ts
{
  skipEmptyTags: false,       // leave tags without data in the document
  maxXmlDepth: 20,
  delimiters: { tagStart: '{', tagEnd: '}', containerTagOpen: '#', containerTagClose: '/', tagOptionsStart: '[', tagOptionsEnd: ']' },
}
```

## Errors

A failed call throws a `TemplateError` whose `code` is one of the `Status` values, the same in every binding:

| Status | Meaning |
| --- | --- |
| `invalidHandle` | the document is closed |
| `invalidArgument` | malformed JSON, an unknown option, a wrong argument |
| `invalidFormat` | the input is not a usable .docx file |
| `io` | a file could not be read or written |
| `templateSyntax` | the tags are wrong: a loop is not closed, for example |
| `templateData` | the data does not fit the template: an unknown `_type`, an image without a format |
| `failed`, `invalidOperation` | anything else; the message explains |

## The native library

It is looked for in this order: `EasyTemplate.load({ libraryPath })`, the `EASYTEMPLATE_LIBRARY` environment variable,
the platform package (`@easytemplate/node-linux-x64`, for example), a local build in a source checkout, and the
system's library path. An error lists every place that was tried.

MIT licensed.
