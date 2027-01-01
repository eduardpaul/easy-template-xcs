# Demos of the published packages

Each folder fills the same templates (`tests/fixtures/files`) with a published package, installed from its registry
the way an application would: a loop, and an image. Each one opens the result again, prints a line per check and exits
with 1 when one fails. The output goes to `out/` in its folder.

| Folder | Package | Run |
| --- | --- | --- |
| `python` | `easytemplate` from PyPI | `pip install -r requirements.txt` then `python demo.py` |
| `dotnet` | `Easy.Template.XCS` from nuget.org | `dotnet run -f net11.0` or `dotnet run -f net10.0` |
| `node` | `@easytemplate/node` from npm (Node 24 or later) | `npm install` then `node demo.mjs` |
| `web` | `@easytemplate/wasm` from npm, in a Web Worker | `npm install` then `node serve.mjs` and open the address it prints |

`node serve.mjs --check` runs the web demo in headless Chrome, Edge or Chromium instead, and exits with its result.

The versions are the last release. The release workflow moves them along with every other version once a release is
out (`eng/set-version.mjs`), and the **Published packages** workflow (`.github/workflows/packages.yml`) then runs all
four demos on Windows, macOS and Linux, x64 and arm64, with the packages it has just published. Run it by hand
(Actions, Published packages, Run workflow) to check any published version.

The folder has its own `Directory.Build.props`, `Directory.Build.targets` and `Directory.Packages.props`, so that
none of the repository's build settings reach the .NET demo: it builds as any application that references the
package would.
