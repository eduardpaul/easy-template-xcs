# easytemplate

**Generate Word documents (.docx) from templates and JSON data, from the command line. No Word needed.**

```sh
npm install -g @easytemplate/cli                  # the native binary for your platform, through npm (or: npx @easytemplate/cli)
dotnet tool install -g Easy.Template.XCS.Cli      # needs the .NET 10 or 11 runtime
```

Or download a single native binary (no .NET needed) for Windows, Linux or macOS from the
[releases](https://github.com/eduardpaul/easy-template-xcs/releases). The npm package
[`@easytemplate/cli`](https://github.com/eduardpaul/easy-template-xcs/blob/main/bindings/cli/README.md) installs the
same binary: npm picks the platform package for your system (Windows, macOS, Linux with glibc; x64 and arm64) and a
small launcher runs it.

```sh
easytemplate tags letter.docx --pretty                                # what the template asks for
easytemplate process letter.docx data.json -o letter-ana.docx         # fill it
easytemplate process letter.docx -o hi.docx --set name=Ana --set city=Lima
easytemplate process mustache.docx data.json -o out.docx --delimiters '{{' '}}'
easytemplate text letter-ana.docx --part headers
cat data.json | easytemplate process letter.docx - -o - > out.docx    # '-' is stdin or stdout
```

## Commands

| Command | |
| --- | --- |
| `process <template.docx> [<data.json>] -o <out.docx>` | Fills the template. `--set name=value` (repeatable) adds text data, `--skip-empty` leaves tags without data in place, `--force` replaces an existing output file |
| `tags <file.docx>` | The tags of the body, headers and footers as JSON; `--pretty` indents it |
| `text <file.docx>` | The text of a part: `--part main` (default), `headers` or `footers` |
| `xml <file.docx>` | The XML of a part |
| `version` | The version of the library |

`process` and `tags` also take `--delimiters <start> <end>` and `--options <options.json>`, a file with any of
`{"delimiters": {...}, "skipEmptyTags": false, "maxXmlDepth": 20}`.

In the data, keys are tag names; a list fills a loop (`{#items}...{/items}`). Images, links and raw XML are objects:

```json
{
  "name": "Ana",
  "items": [{ "product": "Pen", "price": 2 }],
  "logo": { "_type": "image", "source": "<base64>", "format": "image/png", "width": 100, "height": 50 },
  "site": { "_type": "link", "text": "Home", "target": "https://example.com" }
}
```

Output is UTF-8 on every platform. Exit codes: 0 ok, 1 failed, 2 invalid input or usage, 3 not found. The program
works on the files you name and makes no network connections.

MIT licensed.
