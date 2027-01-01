import { realpathSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

import { ABI_VERSION, Status, type Out, type Pointer, type StatusCode } from './abi.generated.ts';
import { dataJson, optionsJson } from './json.ts';
import { TemplateError, check, loadLibrary, optionalString, takeBytes, takeString, type Native } from './native.ts';
import type { DocumentPart, TemplateData, TemplateOptions, TemplateTag } from './types.ts';

export { ABI_VERSION, Status, TemplateError };
export type { StatusCode };
export type * from './types.ts';

export interface LoadOptions {
  /** Full path of the native library. Default: searched for; see findLibrary in library.ts. */
  libraryPath?: string | URL;
}

let loaded: EasyTemplate | undefined;

// Documents that are never closed are released when they are garbage collected. Handles are never reused by the
// library, so a late finalizer cannot close another document.
const finalizer = new FinalizationRegistry<{ native: Native; handle: number }>(({ native, handle }) => {
  try {
    native.documentClose(handle);
  } catch {
    // Nothing useful to do while finalizing.
  }
});

/**
 * The loaded library. `EasyTemplate.load()` has the same shape as in `@easytemplate/wasm` (where it returns a
 * promise), so `const engine = await EasyTemplate.load()` works with either package.
 */
export class EasyTemplate {
  readonly #native: Native;

  /** Version of the library. */
  readonly version: string;

  private constructor(native: Native) {
    this.#native = native;
    this.version = native.version() ?? '';
  }

  /** Loads the native library, once; later calls return the same instance. A process can use only one library. */
  static load(options: LoadOptions = {}): EasyTemplate {
    const wanted = options.libraryPath === undefined ? undefined : toPath(options.libraryPath);
    if (loaded) {
      if (wanted !== undefined && !sameFile(wanted, loaded.libraryPath)) {
        throw new TemplateError(`The native library is already loaded from ${loaded.libraryPath}; a process can use only one.`, Status.invalidOperation);
      }
      return loaded;
    }
    return (loaded = new EasyTemplate(loadLibrary(wanted)));
  }

  /** Path the native library was loaded from. */
  get libraryPath(): string {
    return this.#native.path;
  }

  /** Opens a .docx file, a template or any other, from a path (or file: URL), or from its bytes, which are not kept. */
  open(source: string | URL | Uint8Array | ArrayBuffer): TemplateDocument {
    const native = this.#native;
    const handle: Out<number | bigint> = [0];
    if (typeof source === 'string' || source instanceof URL) {
      check(native, native.documentOpenFile(toPath(source), handle));
    } else {
      const bytes = toBytes(source, 'source must be a path, a file: URL, or the bytes of a .docx file.');
      check(native, native.documentOpen(bytes, bytes.length, handle));
    }
    return createDocument(native, Number(handle[0]));
  }
}

// Documents are created by EasyTemplate only; TemplateDocument hands its private constructor to this module.
let createDocument: (native: Native, handle: number) => TemplateDocument;

/**
 * A Word document held by the native library. Close it with {@link close} or `using`; a document that is forgotten
 * is released when it is garbage collected.
 *
 * A document never changes: {@link process} returns a new file, so one template can be filled any number of times.
 */
export class TemplateDocument implements Disposable {
  readonly #native: Native;
  #handle: number;

  private constructor(native: Native, handle: number) {
    this.#native = native;
    this.#handle = handle;
    finalizer.register(this, { native, handle }, this);
  }

  static {
    createDocument = (native, handle) => new TemplateDocument(native, handle);
  }

  /** Whether {@link close} was called. */
  get closed(): boolean {
    return this.#handle === 0;
  }

  /** The native handle (`easytemplate_document` in easytemplate.h), for passing to other C code; 0 once closed. */
  get handle(): number {
    return this.#handle;
  }

  /** The tags of the body, the headers and the footers, in order. */
  tags(options?: TemplateOptions): TemplateTag[] {
    const json: Out<Pointer> = [null];
    check(this.#native, this.#native.documentTags(this.#open(), optionalString(optionsJson(options)), json));
    return JSON.parse(takeString(this.#native, json[0])) as TemplateTag[];
  }

  /** The text of the body, or of all the headers or footers (a blank line apart). */
  text(part: DocumentPart = 'main'): string {
    requireString(part, 'part');
    const text: Out<Pointer> = [null];
    check(this.#native, this.#native.documentText(this.#open(), part, text));
    return takeString(this.#native, text[0]);
  }

  /** The XML of the body, or of the first header or footer; empty when the document has none. */
  xml(part: DocumentPart = 'main'): string {
    requireString(part, 'part');
    const xml: Out<Pointer> = [null];
    check(this.#native, this.#native.documentXml(this.#open(), part, xml));
    return takeString(this.#native, xml[0]);
  }

  /** Fills the template and returns the new .docx file. `data` is an object, or its JSON. */
  process(data: TemplateData | string, options?: TemplateOptions): Uint8Array {
    const bytes: Out<Pointer> = [null];
    const length: Out<number | bigint> = [0];
    const status = this.#native.documentProcess(
      this.#open(),
      optionalString(dataJson(data)),
      optionalString(optionsJson(options)),
      bytes,
      length,
    );
    check(this.#native, status);
    return takeBytes(this.#native, bytes[0], length[0]);
  }

  /** {@link process} into a file (a path or a file: URL). Nothing is written when processing fails. */
  processFile(path: string | URL, data: TemplateData | string, options?: TemplateOptions): void {
    const target = toPath(path);
    requireString(target, 'path');
    const status = this.#native.documentProcessFile(
      this.#open(),
      optionalString(dataJson(data)),
      optionalString(optionsJson(options)),
      target,
    );
    check(this.#native, status);
  }

  /** Releases the document. Closing it twice does nothing; any other use of a closed document fails. */
  close(): void {
    if (this.#handle !== 0) {
      finalizer.unregister(this);
      this.#native.documentClose(this.#handle);
      this.#handle = 0;
    }
  }

  [Symbol.dispose](): void {
    this.close();
  }

  #open(): number {
    if (this.#handle === 0) {
      throw new TemplateError('The document is closed.', Status.invalidHandle);
    }
    return this.#handle;
  }
}

function toPath(value: string | URL): string {
  return value instanceof URL ? fileURLToPath(value) : value;
}

function requireString(value: unknown, name: string): void {
  if (typeof value !== 'string') {
    throw new TemplateError(`${name} must be a string.`, Status.invalidArgument);
  }
}

/** Bytes given as a Uint8Array (a Buffer is one) or an ArrayBuffer; anything else is refused with `message`. */
function toBytes(data: unknown, message: string): Uint8Array {
  const bytes = data instanceof ArrayBuffer ? new Uint8Array(data) : data;
  if (!(bytes instanceof Uint8Array)) {
    throw new TemplateError(message, Status.invalidArgument);
  }
  return bytes;
}

/** Whether two paths name the same file: made absolute, links resolved, and case ignored where file names ignore it. */
function sameFile(a: string, b: string): boolean {
  const canonical = (path: string): string => {
    const full = resolve(path);
    try {
      return realpathSync.native(full);
    } catch {
      return full;
    }
  };
  const [x, y] = [canonical(a), canonical(b)];
  return process.platform === 'win32' || process.platform === 'darwin' ? x.toLowerCase() === y.toLowerCase() : x === y;
}
