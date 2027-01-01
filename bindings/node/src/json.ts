import { Status } from './abi.generated.ts';
import { TemplateError, messageOf } from './native.ts';

/** Template data as the JSON the library reads: an object, or JSON text passed as it is. Bytes become base64. */
export function dataJson(data: unknown): string | null {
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
export function optionsJson(options: unknown): string | null {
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

/** Looks at the value before its toJSON ran: a Buffer would otherwise arrive as `{ type, data }`. */
function replaceBytes(this: unknown, key: string, converted: unknown): unknown {
  const value = (this as Record<string, unknown>)[key];
  const bytes = value instanceof ArrayBuffer ? new Uint8Array(value) : value;
  return bytes instanceof Uint8Array ? Buffer.from(bytes.buffer, bytes.byteOffset, bytes.byteLength).toString('base64') : converted;
}
