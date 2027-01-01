// Shared by the Node tests: where the build and the fixtures are.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

import { EasyTemplate } from '../src/index.ts';

const root = new URL('../../../', import.meta.url);
export const frameworkUrl = new URL('artifacts/wasm/_framework/', root);

export async function loadEngine(): Promise<EasyTemplate> {
  assert.ok(existsSync(fileURLToPath(frameworkUrl)), `No WebAssembly build at ${frameworkUrl}. Run: npm run build:wasm`);
  return EasyTemplate.load({ frameworkUrl });
}

/** The bytes of a template every binding shares. */
export function template(name: string): Uint8Array {
  return new Uint8Array(readFileSync(new URL(`tests/fixtures/files/${name}`, root)));
}

/** The bytes of an image every binding shares. */
export function resource(name: string): Uint8Array {
  return new Uint8Array(readFileSync(new URL(`tests/fixtures/res/${name}`, root)));
}
