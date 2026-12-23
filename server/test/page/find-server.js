// Which room server a page uses (PROTOCOL.md "Finding the server"). The game's own code should follow the same three steps.

/** http(s) address of the page + server.json's { url } + the player's yes -> WebSocket address, or null = no room server. */
export async function findServer(page, { fetchJson, askPlayer }) {
  const asked = new URL(page).searchParams.get('server');
  if (asked) {
    const url = socketUrl(asked, page);
    return url && (isPrivate(url.hostname) || await askPlayer(url.host)) ? url.href : null;
  }
  const named = await fetchJson(new URL('server.json', page).href).catch(() => null);
  return named?.v === 1 && typeof named.url === 'string' ? socketUrl(named.url, page)?.href ?? null : null;
}

function socketUrl(text, page) {
  try {
    const url = new URL(text, page);
    url.protocol = url.protocol.replace(/^http/, 'ws');
    return /^wss?:$/.test(url.protocol) && !url.username && !url.password ? url : null;
  } catch { return null; }
}

/** This PC or the home network, by number only: any other name can lead anywhere. */
export function isPrivate(hostname) {
  if (hostname === 'localhost' || hostname === '[::1]') return true;
  const ip = /^(\d+)\.(\d+)\.\d+\.\d+$/.exec(hostname);   // URL has already turned 0x7f.1 and the like into this form
  if (!ip) return false;
  const [a, b] = [Number(ip[1]), Number(ip[2])];
  return a === 127 || a === 10 || (a === 172 && b >= 16 && b <= 31) || (a === 192 && b === 168);
}
