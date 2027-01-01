// Fills templates with the published @easytemplate/wasm package, off the page's thread.
import { EasyTemplate } from './node_modules/@easytemplate/wasm/dist/index.js';

self.onmessage = async ({ data: { template, data } }) => {
  try {
    const engine = await EasyTemplate.load();
    const doc = engine.open(template);
    const docx = doc.process(data);
    doc.close();
    const filled = engine.open(docx);
    const result = { version: engine.version, docx, text: filled.text(), xml: filled.xml(), tags: filled.tags().length };
    filled.close();
    self.postMessage(result);
  } catch (error) {
    self.postMessage({ error: String(error?.stack ?? error) });
  }
};
