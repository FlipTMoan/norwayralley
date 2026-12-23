// The file part: right types and ranges, and nothing outside the two folders.
import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import http from 'node:http';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { after, before, test } from 'node:test';
import { startServer } from './helpers.js';

const PORT = 8245, dir = mkdtempSync(path.join(tmpdir(), 'rooms-files-'));
let server;

before(async () => {
  const put = (name, text) => { mkdirSync(path.dirname(path.join(dir, name)), { recursive: true }); writeFileSync(path.join(dir, name), text); };
  put('secret.txt', 'SECRET');
  put('game-old/secret.txt', 'SECRET');
  put('game/index.html', '<p>game');
  put('game/.env', 'SECRET');
  put('game/.git/config', 'SECRET');
  put('game/Build/0123456789abcdef0123456789abcdef.wasm.unityweb', '0123456789');
  put('game/empty.txt', '');
  put('game/manifest.webmanifest', '{}');
  put('data/manifest.json', '{}');
  put('data/dem/1_2.gtdm', 'cell');
  symlinkSync(path.join(dir, 'secret.txt'), path.join(dir, 'game', 'link.txt'));
  symlinkSync(dir, path.join(dir, 'game', 'up'));
  server = await startServer(PORT, { GAME_DIR: path.join(dir, 'game'), DATA_DIR: path.join(dir, 'data') });
});
after(async () => { await server.stop(); rmSync(dir, { recursive: true }); });

/** The path exactly as written: fetch() would tidy "..", an attacker does not. */
const raw = (p, { method = 'GET', headers = {} } = {}) => new Promise((resolve, reject) => {
  http.request({ port: PORT, path: p, method, headers }, (res) => {
    let body = '';
    res.on('data', (d) => { body += d; }).on('end', () => resolve({ status: res.statusCode, headers: res.headers, body }));
  }).on('error', reject).end();
});

test('hands out the game at /unity/ and the data at /data/, as Pages does', async () => {
  assert.equal((await raw('/')).headers.location, '/unity/');
  const page = await raw('/unity/?gl=webgl2');
  assert.deepEqual([page.status, page.headers['content-type'], page.headers['cache-control'], page.body], [200, 'text/html; charset=utf-8', 'no-cache', '<p>game']);
  const wasm = await raw('/unity/Build/0123456789abcdef0123456789abcdef.wasm.unityweb');
  assert.deepEqual([wasm.headers['content-type'], wasm.headers['content-encoding'], wasm.headers['content-length']], ['application/octet-stream', undefined, '10']);
  assert.match(wasm.headers['cache-control'], /immutable/);
  assert.equal((await raw('/unity/manifest.webmanifest')).headers['content-type'], 'application/manifest+json');
  assert.equal((await raw('/data/dem/1_2.gtdm')).body, 'cell');
  assert.deepEqual(JSON.parse((await raw('/unity/server.json')).body), { v: 1, url: '/ws' });
  const empty = await raw('/unity/empty.txt');
  assert.deepEqual([empty.status, empty.body], [200, '']);
});

test('ranges, HEAD and "not changed"', async () => {
  const file = '/unity/Build/0123456789abcdef0123456789abcdef.wasm.unityweb';
  const part = async (range, more) => { const r = await raw(file, { headers: { Range: range, ...more } }); return [r.status, r.headers['content-range'], r.body]; };
  assert.deepEqual(await part('bytes=2-4'), [206, 'bytes 2-4/10', '234']);
  assert.deepEqual(await part('bytes=7-'), [206, 'bytes 7-9/10', '789']);
  assert.deepEqual(await part('bytes=-3'), [206, 'bytes 7-9/10', '789']);
  assert.deepEqual(await part('bytes=8-99'), [206, 'bytes 8-9/10', '89']);
  assert.deepEqual(await part('bytes=10-'), [416, 'bytes */10', '']);
  for (const odd of ['bytes=5-2', 'bytes=0-1,3-4', 'bytes=-', 'lines=1-2', 'bytes=a-b']) assert.equal((await part(odd))[0], 200, odd);
  const head = await raw(file, { method: 'HEAD' });
  assert.deepEqual([head.status, head.headers['content-length'], head.body], [200, '10', '']);
  assert.equal((await raw(file, { headers: { 'If-None-Match': head.headers.etag } })).status, 304);
  assert.equal((await part('bytes=2-4', { 'If-Range': '"older"' }))[0], 200);
});

test('path traversal, hidden files, links that lead out, folders', async () => {
  const tries = ['/unity/../secret.txt', '/unity/%2e%2e/secret.txt', '/unity/..%2fsecret.txt', '/unity/%2e%2e%2fsecret.txt', '/unity/..%5csecret.txt', '/unity/..\\secret.txt',
    '/unity/%252e%252e/secret.txt', '/unity/Build/../../secret.txt', '/unity//secret.txt', '//secret.txt', '/../secret.txt', '/secret.txt', '/unity/%00', '/unity/index.html%00.txt',
    '/unity/..', '/unity/.', '/unity/.env', '/unity/%2eenv', '/unity/.git/config', '/unity/link.txt', '/unity/up/secret.txt', '/unity-old/secret.txt',
    '/unity/../game-old/secret.txt', `/unity/${dir}/secret.txt`, `/unity/${encodeURIComponent(`${dir}/secret.txt`)}`, '/data/../secret.txt', '/data/', '/data', '/unity/Build', '/unity/Build/',
    '/unity/%c0%ae%c0%ae/secret.txt', '/unity/index.html/', `/unity/${'a'.repeat(5000)}`, '/game/index.html', 'http://x/unity/../secret.txt', '*'];
  for (const p of tries) {
    const r = await raw(p);
    assert.equal(r.status, 404, p);
    assert.equal(r.body, 'not found', p);
  }
  assert.deepEqual(server.lines.filter((l) => l.startsWith('error')), []);
});
