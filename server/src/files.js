// Hands out the game's folder at /unity/ and the map data at /data/, as GitHub Pages does, and nothing outside those two.
import { open, realpath } from 'node:fs/promises';
import path from 'node:path';
import { pipeline } from 'node:stream/promises';

const TYPES = {
  '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.css': 'text/css; charset=utf-8',
  '.json': 'application/json', '.webmanifest': 'application/manifest+json', '.txt': 'text/plain; charset=utf-8',
  '.png': 'image/png', '.jpg': 'image/jpeg', '.svg': 'image/svg+xml', '.ico': 'image/x-icon',
  '.mp3': 'audio/mpeg', '.ogg': 'audio/ogg', '.wav': 'audio/wav', '.wasm': 'application/wasm',
};   // the rest (.unityweb, .bundle, the map cells) is plain bytes: Unity's loader unpacks its Brotli itself, so no Content-Encoding

/** Answers a GET or HEAD for a file; false when the address is not one of ours. */
export async function sendFile(req, res, folders) {
  const found = locate(req.url, folders);
  if (!found) return false;
  let file;
  try {
    const real = await realpath(path.join(found.root, ...found.parts));
    if (!real.startsWith(found.root + path.sep)) return false;   // a link that leads out
    file = await open(real);
    const stat = await file.stat();
    if (!stat.isFile()) return false;

    const etag = `"${stat.size.toString(36)}-${Math.floor(stat.mtimeMs).toString(36)}"`;
    const name = path.basename(real);
    res.setHeader('Content-Type', TYPES[path.extname(name).toLowerCase()] ?? 'application/octet-stream');
    res.setHeader('ETag', etag);
    res.setHeader('Accept-Ranges', 'bytes');
    // A name with a content hash never changes; everything else is asked about again (a 304 when it is the same).
    res.setHeader('Cache-Control', /[0-9a-f]{16}/.test(name) ? 'public, max-age=31536000, immutable' : 'no-cache');
    if (req.headers['if-none-match'] === etag) { res.writeHead(304).end(); return true; }

    const range = (req.headers['if-range'] ?? etag) === etag ? readRange(req.headers.range, stat.size) : null;
    if (range === 'outside') { res.writeHead(416, { 'Content-Range': `bytes */${stat.size}` }).end(); return true; }
    const { start, end } = range ?? { start: 0, end: stat.size - 1 };
    if (range) res.setHeader('Content-Range', `bytes ${start}-${end}/${stat.size}`);
    res.writeHead(range ? 206 : 200, { 'Content-Length': end - start + 1 });
    if (req.method === 'HEAD' || end < start) { res.end(); return true; }
    await pipeline(file.createReadStream({ start, end }), res);
    return true;
  } catch (e) {
    if (res.headersSent) { res.destroy(); return true; }   // the player went away in the middle
    if (['ENOENT', 'ENOTDIR', 'EACCES', 'ELOOP', 'ENAMETOOLONG'].includes(e.code)) return false;
    throw e;
  } finally {
    await file?.close();
  }
}

/** The folder and the path inside it. Each part must be an ordinary visible name: no "..", no hidden files, no separators. */
function locate(url, folders) {
  let parts;
  try { parts = url.split('?')[0].split('/').slice(1).map(decodeURIComponent); } catch { return null; }
  const [top, ...rest] = parts;
  if (!Object.hasOwn(folders, top) || !folders[top] || !rest.length) return null;
  if (rest.length === 1 && rest[0] === '') rest[0] = 'index.html';
  if (rest.some((p) => p === '' || p.startsWith('.') || /[/\\\0]/.test(p))) return null;
  return { root: folders[top], parts: rest };
}

/** One range ("bytes=0-99", "bytes=100-", "bytes=-50"); null = send it all, as for the rare list of ranges. */
function readRange(header, size) {
  const m = /^bytes=(\d*)-(\d*)$/.exec(header ?? '');
  if (!m || (!m[1] && !m[2])) return null;
  const start = m[1] ? Number(m[1]) : Math.max(0, size - Number(m[2]));
  const end = m[1] && m[2] ? Math.min(Number(m[2]), size - 1) : size - 1;
  if (m[1] && m[2] && Number(m[2]) < start) return null;
  return start < size ? { start, end } : 'outside';
}
