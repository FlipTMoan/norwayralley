// The unpacking worker (Assets/WebGLTemplates/Rally/lib/unpack.js) without a browser, for the tests (Tests/EditMode/Geo/UnpackerTests.cs):
// one job a line on stdin, {id, op, a, b64}; one answer a line on stdout, {id, ok, ms, b64, error}.
import { createInterface } from 'node:readline';
import { createRequire } from 'node:module';
const { run, back } = createRequire(import.meta.url)('../Assets/WebGLTemplates/Rally/lib/unpack.js');
for await (const line of createInterface({ input: process.stdin })) {
  const { id, op, a, b64 } = JSON.parse(line), t = performance.now();
  let out;
  try {
    const r = await run(op, a, b64 ? new Uint8Array(Buffer.from(b64, 'base64')) : null);
    out = { id, ok: 1, ms: performance.now() - t, b64: r ? Buffer.from(r.buffer, r.byteOffset, r.byteLength).toString('base64') : '' };
    if (r && r.buffer.byteLength > 100000 && r.byteLength === r.buffer.byteLength) back(r.buffer);   // used again, as in the game
  } catch (e) { out = { id, ok: 0, ms: performance.now() - t, error: e.message }; }
  process.stdout.write(JSON.stringify(out) + '\n');
}
