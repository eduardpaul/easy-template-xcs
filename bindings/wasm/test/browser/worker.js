// Fills a template in a Web Worker, as an application does to keep its page responsive.
import { EasyTemplate } from '../../dist/index.js';

self.onmessage = async ({ data: { template, data } }) => {
  try {
    const engine = await EasyTemplate.load();
    const doc = engine.open(template);
    const filled = engine.open(doc.process(data));
    self.postMessage({ text: filled.text() });
  } catch (error) {
    self.postMessage({ error: String(error?.stack ?? error) });
  }
};
