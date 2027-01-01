# easytemplate

**Generate Word documents (.docx) from templates in Python. No Word, no .NET, nothing to compile.**

```sh
pip install easytemplate
```

```python
from pathlib import Path

import easytemplate

with easytemplate.Document.open("invoice.docx") as template:
    template.process_file("invoice-042.docx", {
        "client": "Ana Pérez",
        "items": [{"name": "Pen", "price": 2}, {"name": "Ink", "price": 7.5}],
        "logo": {"_type": "image", "source": Path("logo.png").read_bytes(), "format": "image/png", "width": 120, "height": 40},
        "site": {"_type": "link", "text": "Our site", "target": "https://example.com"},
    })
```

The engine is [Easy.Template.XCS](https://github.com/eduardpaul/easy-template-xcs), a port of
[easy-template-x](https://github.com/alonrbar/easy-template-x), as a prebuilt native library (.NET Native AOT) inside
the wheel, called with `ctypes`. Wheels exist for Windows, macOS and Linux (glibc 2.28 or later), x64 and arm64, and
work with every Python from 3.10 on. The package is typed.

## API

```python
doc = easytemplate.Document.open(source)    # a path, or the bytes of a .docx file
doc.tags(options=None)                      # [{"name", "rawText", "disposition", "placement", "options"}, ...]
doc.text(part="main")                       # "main", "headers" or "footers"
doc.xml(part="main")                        # the XML of the body, or of the first header or footer
doc.process(data, options=None)             # the new .docx file, as bytes
doc.process_file(path, data, options=None)  # ... into a file; nothing is written when it fails
doc.close()                                 # or a with block

easytemplate.version()                      # version of the engine
easytemplate.load(path)                     # only to choose the native library yourself
```

A document never changes, so one template can be filled any number of times, from several threads at once (`ctypes`
releases the GIL during a call).

`data` is a dict or JSON text. Keys are tag names, and a list fills a loop or repeats table rows. Images, links and raw XML are objects with a
`_type`. The template syntax (loops, conditions, tag options, placeholder images) is described in the
[main README](https://github.com/eduardpaul/easy-template-xcs#plugins). The `source` of an image is its bytes or base64 text.

Options are a dict with any of `delimiters` (`tagStart`, `tagEnd`, `containerTagOpen`, `containerTagClose`,
`tagOptionsStart`, `tagOptionsEnd`), `skipEmptyTags` and `maxXmlDepth`; a misspelled one is an error.

A failed call raises `easytemplate.TemplateError`; its `code` is an `easytemplate.Status`: `INVALID_HANDLE`,
`INVALID_ARGUMENT`, `INVALID_FORMAT` (not a .docx file), `IO`, `TEMPLATE_SYNTAX` (a loop is not closed, for example),
`TEMPLATE_DATA` (the data does not fit the template), `INVALID_OPERATION` or `FAILED`.

The `EASYTEMPLATE_LIBRARY` environment variable names another native library than the one in the wheel.

MIT licensed.
