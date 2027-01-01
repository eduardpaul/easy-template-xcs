# @easytemplate/cli

**The `easytemplate` command line, installed from npm: generate Word documents (.docx) from templates and JSON data.
No Word, no .NET.**

```sh
npx @easytemplate/cli tags letter.docx --pretty
npm install -g @easytemplate/cli && easytemplate process letter.docx data.json -o letter-ana.docx
```

The package holds a small launcher; the program itself is a native binary (Native AOT) in a platform package that npm
installs next to it as an optional dependency, only the one for your machine:

| Platform | Package |
| --- | --- |
| Windows x64, arm64 | `@easytemplate/cli-win32-x64`, `@easytemplate/cli-win32-arm64` |
| macOS Apple silicon, Intel | `@easytemplate/cli-darwin-arm64`, `@easytemplate/cli-darwin-x64` |
| Linux x64, arm64 (glibc 2.28 or later) | `@easytemplate/cli-linux-x64`, `@easytemplate/cli-linux-arm64` |

The launcher passes arguments, standard input and output, the exit code and signals straight through. If npm skipped
optional dependencies (`--omit=optional`, or a lockfile made on another platform), it says so and exits with 1.

The program runs on your machine and works on the files you name; it makes no network connections.

The commands and their options are in the
[command line's README](https://github.com/eduardpaul/easy-template-xcs/blob/main/src/Easy.Template.XCS.Cli/README.md).
The same program is also a .NET tool (`dotnet tool install -g Easy.Template.XCS.Cli`) and a download from the
[releases](https://github.com/eduardpaul/easy-template-xcs/releases).

MIT licensed.
