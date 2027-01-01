# Contributing to Easy.Template.XCS

Everything is built from this repository: the .NET library, the native library, the WebAssembly build and the package
of each language. This page is the map.

## How it fits together

```
                 ┌───────────────────────────────────────────────────┐
                 │ Easy.Template.XCS            the template engine  │   Open XML SDK; CoreCLR, Native AOT, Mono/wasm
                 └─────────────────────────┬─────────────────────────┘
                 ┌─────────────────────────┴─────────────────────────┐
                 │ Easy.Template.XCS.Interop    the binding contract │   handles · status codes · JSON · no throws
                 └───────┬───────────────────────────────────┬───────┘
          ┌──────────────┴─────────────┐        ┌────────────┴───────────────┐
          │ ….Native  C ABI            │        │ ….Wasm  [JSExport]         │   transports: convert, never decide
          │ Native AOT shared library  │        │ browser-wasm               │
          └──┬──────────┬──────────┬───┘        └────────────┬───────────────┘
           Node      Python      Dart                   JavaScript
          (koffi)   (ctypes)   (dart:ffi)             (browser, Node)
```

Three rules keep the languages consistent:

1. **Behaviour lives in one place.** `Easy.Template.XCS.Interop` is the whole binding contract in managed code: opaque
   handles that are never reused, a status code for every outcome, JSON for structured results, and no exception ever
   leaving it. The transports only convert arguments and results, so the contract is tested with plain `dotnet test`.
2. **The C ABI is written once.** `include/easytemplate.h` is the source of truth. `tools/Easy.Template.XCS.AbiGen`
   generates the low-level table of each binding from it, and `tests/Easy.Template.XCS.Abi.Tests` fails if the header,
   the library's exports, the status codes or a generated file disagree. Only the idiomatic layer of each binding is
   hand-written.
3. **Every binding runs the same scenarios on the same fixtures** (`tests/fixtures`), against the binary that was just
   built.

```
src/Easy.Template.XCS            the template engine (the NuGet package)
src/Easy.Template.XCS.Cli        the easytemplate command line     -> artifacts/cli/<rid>/
src/Easy.Template.XCS.Interop    the binding contract
src/Easy.Template.XCS.Native     C ABI transport, Native AOT        -> artifacts/native/<rid>/
src/Easy.Template.XCS.Wasm       JavaScript transport, browser-wasm -> artifacts/wasm/_framework/
include/easytemplate.h           the C API
tools/Easy.Template.XCS.AbiGen   header -> generated binding tables
bindings/                        node, wasm, python, dart; cli (the npm launcher of the command line)
samples/packages                 demos that install the published packages
tests/                           .NET tests, the C smoke test, fixtures shared by every language
benchmarks/                      benchmarks, a growth report and the golden-output check
eng/                             validation, Android, versioning and packaging scripts
```

## Targets

| What | Targets |
| --- | --- |
| NuGet package, .NET tool | `net11.0`, `net10.0` |
| Native library, command line, Node packages, Python wheels | `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64` (glibc 2.28), `osx-x64`, `osx-arm64` |
| Native library for Android | `linux-bionic-arm64` (arm64-v8a), `linux-bionic-x64` (x86_64) |
| WebAssembly | `browser-wasm`, on Mono (compiled ahead of time in what ships, interpreted in other builds) and on CoreCLR (`-p:EasyTemplateWasmRuntime=CoreCLR`) |

## Building and testing

You need the .NET 11 SDK (`global.json` pins it), and the .NET 10 runtime to run the library's tests on both targets.
Native AOT also needs the platform's C toolchain: the Visual Studio C++ build tools on Windows, clang on Linux, Xcode
on macOS. The JavaScript tests need Node 24.

The WebAssembly build needs no workload, except when it is compiled ahead of time, as in a release: that needs
`dotnet workload install wasm-tools` and takes several minutes (`-p:EasyTemplateWasmAot=true`, which
`-p:EasyTemplateRelease=true` implies; add `-p:EasyTemplateWasmAot=false` for a release build without it).

```sh
dotnet build Easy.Template.XCS.slnx -c Release               # warnings are errors
dotnet test --solution Easy.Template.XCS.slnx -c Release     # library, binding contract, command line, ABI conformance

dotnet publish src/Easy.Template.XCS.Native -c Release -r win-x64    # or linux-x64, linux-arm64, osx-arm64...
dotnet publish src/Easy.Template.XCS.Cli -c Release -r win-x64
dotnet publish src/Easy.Template.XCS.Wasm -c Release

python -m unittest discover -s bindings/python/tests
cd bindings/node && npm ci && npm test
cd bindings/wasm && npm ci && npm test && npm run test:browser   # Node, then headless Chrome or Edge
cd bindings/dart/easytemplate && dart pub get && dart test
```

One command runs all of it and reports a missing toolchain as skipped rather than passed:

```sh
dotnet run eng/validate.cs
dotnet run eng/validate.cs -- --coreclr    # also the CoreCLR flavor of the WebAssembly build
```

The bindings find the native library on their own: the `EASYTEMPLATE_LIBRARY` environment variable, then the library
packaged with them, then `artifacts/native/<rid>/` of this checkout.

Android (on Linux or macOS, with NDK r27d):

```sh
bash eng/build-android.sh       # artifacts/native/jniLibs/{arm64-v8a,x86_64}/libeasytemplate.so
bash eng/android-smoke.sh       # the C smoke test on the attached device or emulator, once per ABI
```

## Measuring performance

`benchmarks/Easy.Template.XCS.Benchmarks` has a scenario for each feature, at several sizes. It is not part of a release.

```sh
cd benchmarks/Easy.Template.XCS.Benchmarks
dotnet run -c Release -f net11.0 -- growth                       # time and memory per size: what grows faster than its input?
dotnet run -c Release -f net11.0 -- growth loop-rows,conditions  # only these scenarios
dotnet run -c Release -f net11.0 -- --inProcess --job short --filter "*ScenarioBenchmarks*"   # BenchmarkDotNet
dotnet run -c Release -f net11.0 -- golden <dir>                 # the output of every scenario, fixture and random template

dotnet run -c Release -f net11.0 -- dump <dir>                   # templates and data, to time the builds the bindings use:
node bindings.mjs native <dir> loop-rows,tags-paragraphs.1000
node bindings.mjs wasm <dir> loop-rows,tags-paragraphs.1000
```

- `--inProcess` is needed on .NET 11, which BenchmarkDotNet 0.15 does not know yet.
- An optimization does not change the output. Run `golden` before and after, and compare the two `manifest.sha256`.
- In the `growth` report an exponent near 1 is in proportion, and near 2 is quadratic. In the Open XML SDK, children are
  a linked list in one direction: `Remove()`, `InsertBeforeSelf()` and `PreviousSibling()` scan from the first child,
  while `InsertAfterSelf()`, `AppendChild()` and removing the first child do not.
- Measure on the WebAssembly build too: Mono interprets the code there, and is many times slower than the others.

## Adding a function to every language

1. Implement it in `Easy.Template.XCS`, with tests.
2. Expose it in `Easy.Template.XCS.Interop/TemplateInterop.cs` (a status code back, results through `out`, JSON for
   structures) and test the contract in `Easy.Template.XCS.Interop.Tests`.
3. Declare it in `include/easytemplate.h`, export it in `Easy.Template.XCS.Native/NativeExports.cs`, add it to
   `Easy.Template.XCS.Wasm/WasmExports.cs`.
4. `dotnet run --project tools/Easy.Template.XCS.AbiGen` regenerates the binding tables.
5. Add the idiomatic method and the shared scenario to each binding, and to its README.

`dotnet test` fails until steps 3 and 4 agree. A parameter of a kind the ABI does not have yet is refused by the
generator until every emitter maps it, so no binding can fall behind silently.

## Ground rules for the code

- The library and the interop layer must run on Mono in the browser. The build enforces what it can: trimming and AOT
  analysis, browser platform analysis (calling an API the browser lacks is a build error), and ordinary async instead
  of runtime async in those assemblies. `Directory.Build.targets` explains why.
- Reflection over the caller's types stays behind the overloads marked `[RequiresUnreferencedCode]`; the bindings and
  the command line pass JSON.
- Status codes are part of the ABI: never renumbered, new ones added at the end.

## Packages and releases

Versions: `Directory.Build.props` (`VersionPrefix`) holds the last release. The manifests of the language packages
repeat it; `node eng/set-version.mjs --check` fails when they disagree, and CI runs it. Nobody edits them by hand.

A release is a tag, and nothing else: `git tag v1.2.0 && git push origin v1.2.0` (or `v1.2.0-rc.1` for a pre-release).
The tag must not be older than the version on `main`. `.github/workflows/release.yml` then:

1. builds the native library, the command line and a Python wheel on each platform (Linux in AlmaLinux 8, so they need
   only glibc 2.28), the Android libraries and the WebAssembly build, and tests each where it was built;
2. packs everything once: NuGet packages, the npm packages (`@easytemplate/node` and `@easytemplate/cli`, each with one
   package per platform, and `@easytemplate/wasm`), the wheels, and archives of the native libraries, command lines,
   Android libraries and WebAssembly engine, with a `SHA256SUMS`, and checks that the staged npm packages install and
   run;
3. publishes to NuGet, npm and PyPI, then creates the GitHub release with every file attached;
4. commits the version to `main` once npm has it, and not for pre-releases.

Once all three registries are switched on (below), `.github/workflows/packages.yml` (**Published packages**) then waits until the registries serve the new version, and
runs the demos of `samples/packages` with the published packages on every platform.

Every push to `main` runs steps 1 and 2 as a dry run (version `<next patch>-ci.<run>`), and rehearses the publish steps
against throwaway registries (Verdaccio, pypiserver, a local NuGet feed and a draft GitHub release that is deleted
again).

Every tag creates the GitHub release with all the files. Each registry is published to only once it is switched on with
a repository variable, after its one-time trusted-publishing setup:

- **NuGet**: on nuget.org, add a trusted publishing policy for this repository and `release.yml`, then set the
  repository variable `NUGET_USER` to the nuget.org account name.
- **npm**: create the `easytemplate` organization, which owns the `@easytemplate` scope. Trusted publishing is set up
  **per package** on npmjs.com (repository `eduardpaul/easy-template-xcs`, workflow `release.yml`, environment
  `release`): `@easytemplate/node`, `@easytemplate/wasm`, `@easytemplate/cli`, and `@easytemplate/node-<platform>` and
  `@easytemplate/cli-<platform>` for `win32-x64`, `win32-arm64`, `darwin-arm64`, `darwin-x64`, `linux-x64` and
  `linux-arm64` (15 in all). npm lets a package trust a workflow only once it exists, so each is published once by hand
  first, from the tarballs of a release run's `release` artifact. Then set `PUBLISH_NPM` = `true`.
- **PyPI**: add a (pending) trusted publisher for the project `easytemplate`: this repository, workflow `release.yml`,
  environment `release`. Then set `PUBLISH_PYPI` = `true`.
- **GitHub**: create the environment `release` (Settings, Environments), optionally with required reviewers.

The same packages can be built locally:

```sh
dotnet pack src/Easy.Template.XCS -c Release -p:EasyTemplateRelease=true     # likewise Easy.Template.XCS.Cli
node eng/stage-npm.mjs                                          # artifacts/npm/, from what is built in artifacts/
python bindings/python/tools/build_wheel.py                     # artifacts/python/: the wheel of this platform
```

The `package.json` files in the repository are marked private on purpose: publish the staged copies.
