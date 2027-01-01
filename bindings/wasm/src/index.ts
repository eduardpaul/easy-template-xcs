import { ABI_VERSION, Status, type StatusCode } from './abi.generated.ts';
import type { DocumentPart, TemplateData, TemplateOptions, TemplateTag } from './types.ts';

export { ABI_VERSION, Status };
export type { StatusCode };
export type * from './types.ts';

/** A failed call. `code` is one of the {@link Status} values, the same in every Easy.Template.XCS binding. */
export class TemplateError extends Error {
  readonly code: StatusCode;

  constructor(message: string, code: StatusCode = Status.failed, options?: ErrorOptions) {
    super(message, options);
    this.name = 'TemplateError';
    this.code = code;
  }
}

export interface LoadOptions {
  /**
   * URL of the folder that holds `dotnet.js` and the .wasm files (the `_framework` folder of the build).
   * Default: `_framework/` next to this module, where the published package has it.
   */
  frameworkUrl?: string | URL;
}

/** The [JSExport] functions of src/Easy.Template.XCS.Wasm/WasmExports.cs. */
interface WasmExports {
  AbiVersion(): number;
  Version(): string;
  LastErrorCode(): number;
  LastErrorMessage(): string | null;
  DocumentOpen(data: Uint8Array): number;
  DocumentClose(document: number): void;
  DocumentTags(document: number, options: string | null): string;
  DocumentText(document: number, part: string | null): string;
  DocumentXml(document: number, part: string | null): string;
  DocumentProcess(document: number, data: string | null, options: string | null): Uint8Array;
}

// One .NET runtime per JavaScript realm: loading it twice is not supported, and there is nothing to gain.
let loading: { url: string; library: Promise<EasyTemplate> } | undefined;

// Documents that are never closed are released when they are garbage collected. Handles are never reused by the
// library, so a late finalizer cannot close another document.
const finalizer = new FinalizationRegistry<{ exports: WasmExports; handle: number }>(({ exports, handle }) => {
  try {
    exports.DocumentClose(handle);
  } catch {
    // Nothing useful to do while finalizing.
  }
});

/**
 * The loaded engine. Get it with {@link EasyTemplate.load}, once; then every call is synchronous and runs on the
 * thread that loaded it. A page that fills very large templates can load the package in a Web Worker of its own.
 */
export class EasyTemplate {
  readonly #exports: WasmExports;

  /** Version of the library. */
  readonly version: string;

  private constructor(exports: WasmExports) {
    this.#exports = exports;
    this.version = exports.Version();
  }

  /** Downloads and starts the WebAssembly build. Later calls return the same instance. */
  static load(options: LoadOptions = {}): Promise<EasyTemplate> {
    let base: URL;
    try {
      base = frameworkBase(options.frameworkUrl);
    } catch (error) {
      return Promise.reject(error);
    }
    const url = base.href;
    if (loading) {
      if (loading.url !== url) {
        return Promise.reject(new TemplateError(`EasyTemplate is already loaded from ${loading.url}, not ${url}; a page can use only one build.`, Status.invalidOperation));
      }
      return loading.library;
    }
    const library = EasyTemplate.#start(base);
    loading = { url, library };
    // A failed load may be retried (a network error, a wrong URL).
    library.catch(() => {
      if (loading?.library === library) {
        loading = undefined;
      }
    });
    return library;
  }

  static async #start(base: URL): Promise<EasyTemplate> {
    const url = base.href;
    // dotnet.js inside the folder, keeping the folder URL's query (a cache-busting version, a signed URL).
    const script = new URL('dotnet.js', base);
    script.search = base.search;
    let exports: WasmExports;
    try {
      const { dotnet } = await import(/* webpackIgnore: true */ /* @vite-ignore */ script.href);
      const runtime = await dotnet.create();
      const assembly = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
      exports = assembly.Easy.Template.XCS.Wasm.WasmExports;
    } catch (error) {
      throw new TemplateError(`Could not load the Easy.Template.XCS WebAssembly build from ${url}: ${messageOf(error)}`, Status.failed, { cause: error });
    }
    const abi = exports.AbiVersion();
    if (abi !== ABI_VERSION) {
      throw new TemplateError(`The WebAssembly build at ${url} has ABI version ${abi}; this package needs ${ABI_VERSION}. Use both from the same release.`);
    }
    return new EasyTemplate(exports);
  }

  /** Opens the bytes of a .docx file, a template or any other. They are copied. */
  open(data: Uint8Array | ArrayBuffer): TemplateDocument {
    const bytes = toBytes(data, 'data must be a Uint8Array or an ArrayBuffer holding a .docx file.');
    return createDocument(this.#exports, call(this.#exports, () => this.#exports.DocumentOpen(bytes)));
  }
}

// Documents are created by EasyTemplate only; TemplateDocument hands its private constructor to this module.
let createDocument: (exports: WasmExports, handle: number) => TemplateDocument;

/**
 * A Word document held by the engine. Close it with {@link close} or `using`; a document that is forgotten is
 * released when it is garbage collected.
 *
 * A document never changes: {@link process} returns a new file, so one template can be filled any number of times.
 */
export class TemplateDocument implements Disposable {
  readonly #exports: WasmExports;
  #handle: number;

  private constructor(exports: WasmExports, handle: number) {
    this.#exports = exports;
    this.#handle = handle;
    finalizer.register(this, { exports, handle }, this);
  }

  static {
    createDocument = (exports, handle) => new TemplateDocument(exports, handle);
  }

  /** Whether {@link close} was called. */
  get closed(): boolean {
    return this.#handle === 0;
  }

  /** The tags of the body, the headers and the footers, in order. */
  tags(options?: TemplateOptions): TemplateTag[] {
    const json = optionsJson(options);
    return JSON.parse(this.#call((handle) => this.#exports.DocumentTags(handle, json))) as TemplateTag[];
  }

  /** The text of the body, or of all the headers or footers (a blank line apart). */
  text(part: DocumentPart = 'main'): string {
    requireString(part, 'part');
    return this.#call((handle) => this.#exports.DocumentText(handle, part));
  }

  /** The XML of the body, or of the first header or footer; empty when the document has none. */
  xml(part: DocumentPart = 'main'): string {
    requireString(part, 'part');
    return this.#call((handle) => this.#exports.DocumentXml(handle, part));
  }

  /** Fills the template and returns the new .docx file. `data` is an object, or its JSON. */
  process(data: TemplateData | string, options?: TemplateOptions): Uint8Array {
    const [values, settings] = [dataJson(data), optionsJson(options)];
    return this.#call((handle) => this.#exports.DocumentProcess(handle, values, settings));
  }

  /** Releases the document. Closing it twice does nothing; any other use of a closed document fails. */
  close(): void {
    if (this.#handle !== 0) {
      finalizer.unregister(this);
      this.#exports.DocumentClose(this.#handle);
      this.#handle = 0;
    }
  }

  [Symbol.dispose](): void {
    this.close();
  }

  #call<T>(action: (handle: number) => T): T {
    if (this.#handle === 0) {
      throw new TemplateError('The document is closed.', Status.invalidHandle);
    }
    return call(this.#exports, () => action(this.#handle));
  }
}

/**
 * The framework folder as an absolute URL whose path ends in '/', its query kept. A relative URL is relative to the
 * page or worker, or to this module where there is no location (Node).
 */
function frameworkBase(frameworkUrl: string | URL | undefined): URL {
  if (frameworkUrl === undefined || frameworkUrl === null) {
    return new URL('./_framework/', import.meta.url);
  }
  let url: URL;
  try {
    url = new URL(frameworkUrl, globalThis.location?.href ?? import.meta.url);
  } catch (error) {
    throw new TemplateError(`frameworkUrl is not a valid URL: ${String(frameworkUrl)}`, Status.invalidArgument, { cause: error });
  }
  url.hash = '';
  if (!url.pathname.endsWith('/')) {
    url.pathname += '/';
  }
  return url;
}

/**
 * Runs a call into the library; a failure becomes an {@link TemplateError}. A failure the library recorded arrives with
 * the library's message and gets its status code. Anything else (an argument JavaScript could not pass) never reached
 * the library, whose last error then belongs to an earlier call: it is reported as it is, with `Status.failed`.
 */
function call<T>(exports: WasmExports, action: () => T): T {
  try {
    return action();
  } catch (error) {
    if (error instanceof TemplateError) {
      throw error;
    }
    const code = exports.LastErrorCode();
    const message = exports.LastErrorMessage();
    if (code !== Status.ok && message !== null && error instanceof Error && error.message === message) {
      throw new TemplateError(message, code as StatusCode, { cause: error });
    }
    throw new TemplateError(messageOf(error), Status.failed, { cause: error });
  }
}

/** Template data as the JSON the library reads: an object, or JSON text passed as it is. Bytes become base64. */
function dataJson(data: unknown): string | null {
  if (data === undefined || data === null) {
    return null;
  }
  if (typeof data === 'string') {
    return data;
  }
  if (typeof data !== 'object' || Array.isArray(data)) {
    throw new TemplateError('data must be an object of tag names and values, or its JSON.', Status.invalidArgument);
  }
  return toJson(data, 'data');
}

/** An options object as JSON, or null (the library's defaults) when it sets nothing. */
function optionsJson(options: unknown): string | null {
  if (options === undefined || options === null) {
    return null;
  }
  if (typeof options !== 'object') {
    throw new TemplateError('options must be an object.', Status.invalidArgument);
  }
  const json = toJson(options, 'options');
  return json === '{}' ? null : json;
}

function toJson(value: object, name: string): string {
  try {
    return JSON.stringify(value, replaceBytes);
  } catch (error) {
    throw new TemplateError(`${name} cannot be written as JSON: ${messageOf(error)}`, Status.invalidArgument, { cause: error });
  }
}

/** Looks at the value before its toJSON ran: a Node Buffer would otherwise arrive as `{ type, data }`. */
function replaceBytes(this: unknown, key: string, converted: unknown): unknown {
  const value = (this as Record<string, unknown>)[key];
  const bytes = value instanceof ArrayBuffer ? new Uint8Array(value) : value;
  return bytes instanceof Uint8Array ? base64(bytes) : converted;
}

function base64(bytes: Uint8Array): string {
  // In pieces: a call takes only so many arguments.
  const piece = 0x8000;
  let binary = '';
  for (let start = 0; start < bytes.length; start += piece) {
    binary += String.fromCharCode(...bytes.subarray(start, start + piece));
  }
  return btoa(binary);
}

function toBytes(data: Uint8Array | ArrayBuffer, message: string): Uint8Array {
  const bytes = data instanceof ArrayBuffer ? new Uint8Array(data) : data;
  if (!(bytes instanceof Uint8Array)) {
    throw new TemplateError(message, Status.invalidArgument);
  }
  return bytes;
}

function requireString(value: unknown, name: string): void {
  if (typeof value !== 'string') {
    throw new TemplateError(`${name} must be a string.`, Status.invalidArgument);
  }
}

function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}
