import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after } from 'node:test';
import { fileURLToPath } from 'node:url';

/** The repository root (bindings/node/test is three levels below it). */
export const repositoryRoot = fileURLToPath(new URL('../../../', import.meta.url));
export const packageRoot = join(repositoryRoot, 'bindings', 'node');

/** Path of a template every binding shares. */
export function template(name: string): string {
  return join(repositoryRoot, 'tests', 'fixtures', 'files', name);
}

/** The bytes of an image every binding shares. */
export function resource(name: string): Buffer {
  return readFileSync(join(repositoryRoot, 'tests', 'fixtures', 'res', name));
}

/** A temporary folder for one test file, removed when it finishes. */
export function tempDirectory(): string {
  const directory = mkdtempSync(join(tmpdir(), 'easytemplate-node-'));
  after(() => rmSync(directory, { recursive: true, force: true }));
  return directory;
}
