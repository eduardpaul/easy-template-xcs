# easytemplate

**Generate Word documents (.docx) from templates in Dart and Flutter, without Word and without a server.**

```dart
import 'dart:io';
import 'package:easytemplate/easytemplate.dart';

void main() {
  final template = TemplateDocument.open('invoice.docx');
  try {
    template.processFile('invoice-042.docx', {
      'client': 'Ana Pérez',
      'items': [{'name': 'Pen', 'price': 2}, {'name': 'Ink', 'price': 7.5}],
      'logo': {'_type': 'image', 'source': File('logo.png').readAsBytesSync(), 'format': 'image/png', 'width': 120, 'height': 40},
      'site': {'_type': 'link', 'text': 'Our site', 'target': 'https://example.com'},
    });
  } finally {
    template.close();
  }
}
```

The engine is [Easy.Template.XCS](https://github.com/eduardpaul/easy-template-xcs), a port of
[easy-template-x](https://github.com/alonrbar/easy-template-x), as a native library (.NET Native AOT) called with
`dart:ffi`.

## Installing

The package is used from this repository (it is not on pub.dev):

```yaml
dependencies:
  easytemplate:
    git:
      url: https://github.com/eduardpaul/easy-template-xcs.git
      path: bindings/dart/easytemplate
```

It needs the native library, from the [releases](https://github.com/eduardpaul/easy-template-xcs/releases) or a build
of this repository:

- **Android**: copy `jniLibs/arm64-v8a` and `jniLibs/x86_64` (`easytemplate-android-<version>-jniLibs.zip`, or
  `bash eng/build-android.sh`) into `android/app/src/main/jniLibs/`.
- **Linux, Windows, macOS**: next to the program in a Flutter bundle (`lib/` on Linux, `Frameworks/` on macOS), on the
  system's library path, or anywhere with the `EASYTEMPLATE_LIBRARY` environment variable or `EasyTemplate.load(path)`.

## API

```dart
final doc = TemplateDocument.open(path);    // or TemplateDocument.fromBytes(bytes), for an asset
doc.tags([options]);                        // [{name, rawText, disposition, placement, options}, ...]
doc.text([part]);                           // 'main', 'headers' or 'footers'
doc.xml([part]);
doc.process(data, options: {...});          // the new .docx file, as a Uint8List
doc.processFile(path, data);                // ... into a file; nothing is written when it fails
doc.close();
```

A document never changes, so one template can be filled any number of times. Calls are synchronous: in a Flutter app,
fill very large templates inside `Isolate.run`.

`data` is a `Map` or JSON text. Keys are tag names, and a list fills a loop or repeats table rows. Images, links and raw XML are objects with a
`_type`. The template syntax (loops, conditions, tag options, placeholder images) is described in the
[main README](https://github.com/eduardpaul/easy-template-xcs#plugins). The `source` of an image is a `Uint8List` or base64 text.

Options are a `Map` with any of `delimiters`, `skipEmptyTags` and `maxXmlDepth`; a misspelled one is an error. A failed
call throws a `TemplateException` whose `code` is one of the `EasyTemplateStatus` values.

MIT licensed.
