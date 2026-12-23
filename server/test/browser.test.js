// The real thing: two pages in headless Chrome open a room, knock, get in and talk over a direct data channel.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { existsSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import WebSocket from 'ws';
import { startServer } from './helpers.js';

const PORT = 8247, DEBUG_PORT = 9471;
const HOST = process.env.TEST_HOST ?? 'localhost';   // this PC's LAN address: the same without the freedoms a browser gives localhost
const chromePath = [process.env.CHROME, '/usr/bin/google-chrome', '/usr/bin/chromium', '/usr/bin/chromium-browser'].find((p) => p && existsSync(p));

async function openPage(url) {
  const { webSocketDebuggerUrl } = await (await fetch(`http://127.0.0.1:${DEBUG_PORT}/json/new?${encodeURIComponent(url)}`, { method: 'PUT' })).json();
  const ws = new WebSocket(webSocketDebuggerUrl), open = new Map();
  await new Promise((resolve) => ws.on('open', resolve));
  ws.on('message', (data) => { const m = JSON.parse(data); open.get(m.id)?.(m); });
  let n = 0;
  /** Runs in the page; waits for its promise; its error is ours. */
  const run = async (expression) => {
    const id = ++n;
    const { result, error } = await new Promise((resolve) => { open.set(id, resolve); ws.send(JSON.stringify({ id, method: 'Runtime.evaluate', params: { expression: `(async () => { ${expression} })()`, awaitPromise: true, returnByValue: true } })); });
    if (error) throw new Error(error.message);
    if (result.exceptionDetails) throw new Error(result.exceptionDetails.exception?.description ?? result.exceptionDetails.text);
    return result.result.value;
  };
  for (let i = 0; ; i++) {
    if (await run('return Boolean(window.ready)').catch(() => false)) break;   // an error while the page is still changing
    if (i > 100) throw new Error('the page did not load');
    await new Promise((r) => setTimeout(r, 50));
  }
  return run;
}

test('two browser pages meet through the server and then talk directly', { skip: !chromePath && 'no Chrome here', timeout: 60_000 }, async () => {
  const server = await startServer(PORT, { ...(process.env.TEST_HOST && { HOST }), GAME_DIR: fileURLToPath(new URL('./page', import.meta.url)) });
  const profile = mkdtempSync(path.join(tmpdir(), 'rooms-chrome-'));
  const chrome = spawn(chromePath, ['--headless=new', `--remote-debugging-port=${DEBUG_PORT}`, `--user-data-dir=${profile}`, '--no-first-run', '--disable-gpu', '--disable-background-networking', 'about:blank'], { stdio: 'ignore' });
  try {
    for (let i = 0; i < 100; i++) try { await fetch(`http://127.0.0.1:${DEBUG_PORT}/json/version`); break; } catch { await new Promise((r) => setTimeout(r, 100)); }
    const start = `
      window.got = [];
      const url = await findServer(location.href, { fetchJson: async (u) => (await fetch(u)).json(), askPlayer: async () => false });
      window.me = new RoomClient(url, { onMessage: (from, text) => got.push(text) });
      await me.open();
      window.until = async (f) => { for (let i = 0; i < 200; i++) { if (f()) return; await new Promise((r) => setTimeout(r, 50)); } throw new Error('waited too long: ' + f); };
      window.channel = () => [...me.links.values()][0]?.channel;`;
    const host = await openPage(`http://${HOST}:${PORT}/unity/`), guest = await openPage(`http://${HOST}:${PORT}/unity/`);
    await host(start);
    await guest(start);
    const code = await host(`me.send({ t: 'create', name: 'ELG-42', car: 'porsche', stage: 'Rv7' }); return (await me.next('in')).code;`);
    await guest(`me.send({ t: 'knock', code: '${code}', name: 'REV-17', car: 'mv6' }); await me.next('waiting');`);
    assert.equal(await guest('return me.links.size'), 0);   // nothing connects before the yes
    await host(`const k = await me.next('knock'); if (k.name !== 'REV-17') throw new Error(k.name); me.send({ t: 'answer', knock: k.knock, yes: true });`);
    for (const page of [host, guest]) await page(`await until(() => channel()?.readyState === 'open');`);
    await host(`channel().send('hei fra ELG-42');`);
    await guest(`channel().send('hei fra REV-17');`);
    assert.deepEqual(await guest('await until(() => got.length); return got'), ['hei fra ELG-42']);
    assert.deepEqual(await host('await until(() => got.length); return got'), ['hei fra REV-17']);

    // The direct line does not need the server; and "removed" ends it on both sides.
    await guest(`me.ws.close(); await new Promise((r) => setTimeout(r, 100)); channel().send('still here');`);
    assert.equal((await host('await until(() => got.length > 1); return got'))[1], 'still here');
    await guest(`const { room, id, secret } = me.place; await me.open(); me.send({ t: 'back', room, id, secret }); await me.next('in');`);
    assert.equal(await guest('return me.links.size'), 1);
    await host(`me.send({ t: 'remove', id: [...me.links.keys()][0] }); await until(() => me.links.size === 0);`);
    await guest(`if ((await me.next('closed')).why !== 'removed') throw new Error('why'); await until(() => me.links.size === 0);`);
  } finally {
    chrome.kill();
    await new Promise((resolve) => (chrome.exitCode === null && chrome.signalCode === null ? chrome.on('exit', resolve) : resolve()));
    await server.stop();
    rmSync(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
  }
});
