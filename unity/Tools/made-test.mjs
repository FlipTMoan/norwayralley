// The counter of what the page makes (Assets/WebGLTemplates/Rally/lib/made.js), run in node with --expose-gc; PageMadeTests.cs starts it. Exits 0 and says "ok", else throws.
import assert from 'node:assert'; import { readFileSync } from 'node:fs';
globalThis.location = { search: process.argv[2] || '' }; globalThis.window = globalThis;
(0, eval)(readFileSync(new URL('../Assets/WebGLTemplates/Rally/lib/made.js', import.meta.url), 'utf8'));
const MB = 1048576, wait = ms => new Promise(r => setTimeout(r, ms));
async function use() {
  const reader = new Response(new Uint8Array(3 * MB)).body.getReader(); let got = 0;
  for (;;) { const c = await reader.read(); if (c.done) break; got += c.value.byteLength; }
  assert.equal(got, 3 * MB, 'the pieces come through as they were');
  const a = new Response('x'), b = new Response('y'); a.parsedBody = new Uint8Array(2 * MB);
  assert.equal(a.parsedBody.length, 2 * MB); assert.equal(b.parsedBody, undefined, 'each answer has its own file');
  assert.equal((await new Response(new Uint8Array(5 * MB)).arrayBuffer()).byteLength, 5 * MB);
  rallyMade('map store, read', 40 * MB, new ArrayBuffer(40 * MB)); rallyMade('words', 100);
}
await use();
const line = rallyMade.text(false), all = rallyMade.text(true);
// (node reads a whole download through the piece reader itself, so its 5 MB are among the pieces too; a browser does not)
assert.match(line, /: 55 MB in \d+ pieces since the start \| most: map store, read 40, downloads, the pieces 8\.0, downloads read whole 5\.0, downloads, whole files 2\.0$/, line);
assert.match(all, /^map store, read: 1 pieces, 40 MB in all, 0 MB in the last full minute, largest 40 MB/, all);
if (process.argv[2]) {   // ?memlog: made less collected; the counter keeps nothing alive
  assert.match(all, /map store, read: .*not cleared yet 40 MB/);
  for (let i = 0; i < 20 && /map store, read: .*yet [1-9]/.test(rallyMade.text(true)); i++) { globalThis.gc(); await wait(20); }
  assert.match(rallyMade.text(true), /map store, read: .*not cleared yet 0 MB/, 'cleared once nobody has it');
} else assert.doesNotMatch(all, /not cleared yet/);
console.log('ok'); process.exit(0);
