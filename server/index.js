#!/usr/bin/env node
// node server          rooms on this PC only
// node server --lan    rooms and the game itself for everybody on the home network
import { existsSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { makeApp } from './src/app.js';
import { readConfig } from './src/config.js';

const args = process.argv.slice(2);
if (args.some((a) => a !== '--lan')) {
  console.error('usage: node server [--lan]     settings: server/.env.example');
  process.exit(2);
}

const envFile = process.env.ENV_FILE || path.join(path.dirname(fileURLToPath(import.meta.url)), '.env');
let config;
try {
  if (process.env.ENV_FILE || existsSync(envFile)) process.loadEnvFile(envFile);   // what is set outside the file wins
  config = readConfig(process.env, { lan: args.includes('--lan') });
} catch (e) {
  console.error(`The room server cannot start:\n${e.message}`);
  process.exit(1);
}

const app = makeApp(config);
try { await app.listen(); } catch (e) {
  console.error(e.code === 'EADDRINUSE' ? `Port ${config.port} is in use: stop the other program or set PORT.`
    : e.code === 'EADDRNOTAVAIL' ? `HOST=${config.host} is not an address of this PC.`
      : e.code === 'EACCES' ? `Port ${config.port} is not allowed for this user: set PORT to 1024 or more.` : `Cannot listen: ${e.message}`);
  process.exit(1);
}

if (config.lan) {
  console.log(`\n  Open this on every phone and PC on the same network:\n\n      ${config.url}/\n`);
  if (!config.dataDir) console.log('  DATA_DIR is not set: the game asks the map services on the internet and loads more slowly.\n');
} else {
  console.log(`room server on ${config.url} (WebSocket at /ws)${config.gameDir ? `, the game at ${config.url}/unity/` : ''}`);
}
console.log('Ctrl+C stops it.');

for (const signal of ['SIGINT', 'SIGTERM']) process.on(signal, async () => { await app.stop(); process.exit(0); });
