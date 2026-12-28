#!/usr/bin/env python3
"""
Download every NVDB object of the types the games use, for the whole of Norway, as raw API pages.

Each type is paged through the NVDB API v4 (1000 objects a page, following metadata.neste.href) with the same
fields the game asks for, and every page is kept gzipped as  <out>/nvdb/<type>/<nnnnnn>.json.gz . A state file
per type remembers the next page's URL, so a stopped run continues where it left off; a finished type has a
DONE file. bake_nvdb.py turns these pages into the bundled per-cell files.

Politeness: at most 2 requests in flight (--workers), a 1 s pause after every page, exponential back-off on errors,
Retry-After honoured on 429, and a 403 (or repeated 429s) stops that type and writes <out>/nvdb/BLOCKED.

Usage:  python3 -I bake/download_nvdb.py [--out ~/rally-bake/raw] [--types 96,105] [--workers 2] [--max-mb 20]
"""
import argparse, gzip, json, os, sys, time, urllib.request, urllib.error
from concurrent.futures import ThreadPoolExecutor

BASE = "https://nvdbapiles.atlas.vegvesen.no/vegobjekter/api/v4/vegobjekter"
PAUSE = 1.0   # seconds between pages per worker; with 2 workers that is well under one request a second on average
HEADERS = {"X-Client": "grand-tour-norway-bake", "Accept": "application/json", "Accept-Encoding": "gzip", "User-Agent": "grand-tour-norway-bake/1.0"}
# type: fields, as the games ask for them (unity/Assets/_Rally/Runtime/Geo/Signs/*.cs)
TYPES = {
    96: "geometri,egenskaper,lokasjon",    # Skiltplate (signs)
    105: "geometri,egenskaper,lokasjon",   # Fartsgrense (speed limits)
    241: "geometri,egenskaper,lokasjon",   # Vegdekke (road surface)
    838: "geometri,egenskaper,lokasjon",   # Vegbredde, beregnet (road width)
    583: "geometri,egenskaper,lokasjon",   # Vegbredde (historic width)
    87: "geometri,egenskaper,relasjoner",  # Belysningspunkt (street light)
    181: "geometri,egenskaper,relasjoner", # Lysmast (light mast)
    86: "geometri,egenskaper,relasjoner",  # Belysningsstrekning (lit stretch)
    89: "geometri,egenskaper,relasjoner",  # Signalanlegg (traffic light plant)
    90: "geometri,egenskaper,relasjoner",  # Signalpunkt
    91: "geometri,egenskaper,relasjoner",  # Signalhode
    162: "geometri,egenskaper,lokasjon,relasjoner",  # ATK-punkt (speed camera)
    823: "geometri,egenskaper,lokasjon,relasjoner",  # ATK, influensstrekning (average speed section)
    # 2026-12-08, for more lifelike roads and gameplay (owner's pick):
    99: "geometri,egenskaper,lokasjon",    # Vegoppmerking, langsgående (lane / edge lines)
    519: "geometri,egenskaper,lokasjon",   # Vegoppmerking, tverrgående (stop lines, crossings)
    48: "geometri,egenskaper,lokasjon",    # Fortau (sidewalk)
    25: "geometri,egenskaper,lokasjon",    # Leskur (bus shelter)
    47: "geometri,egenskaper,lokasjon",    # Trafikklomme (lay-by, bus stop)
    60: "geometri,egenskaper,lokasjon",    # Bru (bridge)
    581: "geometri,egenskaper,lokasjon,relasjoner",  # Tunnel
    67: "geometri,egenskaper,lokasjon,relasjoner",   # Tunnelløp (tunnel tube)
    69: "geometri,egenskaper,lokasjon,relasjoner",   # Tunnelportal
    # 2026-12-27, what hangs and stands in tunnels (owner's yes the same day):
    500: "geometri,egenskaper,lokasjon,relasjoner",  # Nødstasjon (emergency station)
    801: "geometri,egenskaper,lokasjon,relasjoner",  # Nødutgang (emergency exit)
    209: "geometri,egenskaper,lokasjon,relasjoner",  # Hydrant
    64: "geometri,egenskaper,lokasjon",    # Ferjekai (ferry quay)
    770: "geometri,egenskaper,lokasjon,relasjoner",  # Ferjesamband (ferry connection)
    103: "geometri,egenskaper,lokasjon",   # Fartsdemper (speed bump)
    174: "geometri,egenskaper,lokasjon",   # Gangfelt (pedestrian crossing)
    291: "geometri,egenskaper,lokasjon",   # Viltfare (wildlife danger stretch)
    639: "geometri,egenskaper,lokasjon",   # Kurvatur, horisontalelement (curve radius)
    640: "geometri,egenskaper,lokasjon",   # Kurvatur, vertikalelement
    825: "geometri,egenskaper,lokasjon",   # Kurvatur, stigning (gradient)
    777: "geometri,egenskaper,lokasjon,relasjoner",  # Turistveg (National Tourist Route)
    343: "geometri,egenskaper,lokasjon",   # Stedsnavn (place name)
}


received = [0]   # bytes over the line this run (packed where the service packs)


class Blocked(Exception):
    """NVDB said no (403) or too many requests (429) beyond what waiting fixes, or --max-mb is reached: stop instead of pressing on."""


def get(url, tries=8):
    """One page, politely: on a network error or a 5xx wait (5 s doubling, at most 10 min); on 429 wait what
    Retry-After says (or 2 min) and give up after 3 of them; a 403 stops at once."""
    throttled = 0
    for i in range(tries):
        try:
            req = urllib.request.Request(url, headers=HEADERS)
            with urllib.request.urlopen(req, timeout=120) as r:
                body = r.read()
                received[0] += len(body)
                return gzip.decompress(body) if r.headers.get("Content-Encoding") == "gzip" else body
        except urllib.error.HTTPError as e:
            if e.code == 403:
                raise Blocked(f"403 from NVDB on {url}")
            if e.code == 429:
                throttled += 1
                if throttled > 3:
                    raise Blocked(f"429 from NVDB three times on {url}")
                wait = int(e.headers.get("Retry-After") or 120)
            elif 400 <= e.code < 500:
                raise
            else:
                wait = min(600, 5 * 2 ** i)
            print(f"  HTTP {e.code}, waiting {wait}s", flush=True)
            time.sleep(wait)
        except (urllib.error.URLError, TimeoutError, ConnectionError) as e:
            wait = min(600, 5 * 2 ** i)
            print(f"  retry in {wait}s after {e}", flush=True)
            time.sleep(wait)
    raise RuntimeError(f"giving up on {url}")


def download(type_id, include, out, max_mb):
    d = os.path.join(out, "nvdb", str(type_id))
    os.makedirs(d, exist_ok=True)
    if os.path.exists(os.path.join(d, "DONE")):
        return f"{type_id}: already done"
    state = os.path.join(d, "next.txt")
    url = open(state).read().strip() if os.path.exists(state) else f"{BASE}/{type_id}?srid=5973&inkluder={include}&antall=1000"
    page = len([f for f in os.listdir(d) if f.endswith(".json.gz")])
    objects = 0
    t0 = time.time()
    while url:
        if received[0] > max_mb * 1e6:
            raise Blocked(f"{received[0] / 1e6:.1f} MB received, the limit is {max_mb:g} MB")
        body = get(url)
        data = json.loads(body)
        n = len(data.get("objekter", []))
        if n:
            tmp = os.path.join(d, f"{page:06d}.json.gz.tmp")
            with gzip.open(tmp, "wb", compresslevel=6) as f:
                f.write(body)
            os.replace(tmp, os.path.join(d, f"{page:06d}.json.gz"))
            page += 1
            objects += n
        nxt = (data.get("metadata") or {}).get("neste") or {}
        returned = (data.get("metadata") or {}).get("returnert", n)
        url = nxt.get("href") if returned and n else None
        with open(state, "w") as f:
            f.write(url or "")
        if page % 50 == 0 and n:
            print(f"{type_id}: page {page}, {objects} objects this run, {time.time() - t0:.0f}s", flush=True)
        time.sleep(PAUSE)   # polite pacing: one request per worker at a time, a pause between pages
    open(os.path.join(d, "DONE"), "w").write(time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()))
    return f"{type_id}: done, {page} pages"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--types", default=",".join(map(str, TYPES)))
    ap.add_argument("--workers", type=int, default=2)
    ap.add_argument("--max-mb", type=float, default=float("inf"), help="stop when this much has come over the line (the size that was agreed)")
    a = ap.parse_args()
    types = [int(t) for t in a.types.split(",")]
    # The big types first so they finish together with the small ones.
    order = sorted(types, key=lambda t: -{616: 13, 96: 12, 105: 10, 640: 9.6, 639: 9.5, 87: 9, 838: 8, 825: 7, 181: 5, 99: 3, 583: 2, 241: 2, 519: 2}.get(t, 0))
    with ThreadPoolExecutor(a.workers) as ex:
        def run(t):
            try:
                return download(t, TYPES[t], a.out, a.max_mb)
            except Blocked as e:
                open(os.path.join(a.out, "nvdb", "BLOCKED"), "a").write(f"{t}: {e}\n")
                return f"{t}: STOPPED - {e}"
            except RuntimeError as e:   # one page kept failing (connection resets): this type waits for the next run
                return f"{t}: FAILED, resumable - {e}"
        for msg in ex.map(run, order):
            print(msg, flush=True)
    print(f"{received[0] / 1e6:.1f} MB received")


if __name__ == "__main__":
    sys.exit(main())
