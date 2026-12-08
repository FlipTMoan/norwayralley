#!/usr/bin/env python3
"""
Kartverket's national terrain model DTM 10 (UTM33, 2021 edition) for the bundle's coarse terrain (bake_terrain.py):
254 zipped GeoTIFF sheets of 50 x 50 km from Geonorge's static file server (the Atom feed, not the WCS), ~20 GB.
Politely: one file at a time, 2 s between files, back-off on errors, stop on 403/429. Resumable (a finished zip is
kept, a partial one is fetched again); each zip is checked before it counts.

Usage:  python3 -I bake/download_dtm10.py [--out ~/rally-bake/raw/dtm10]
"""
import argparse, os, re, sys, time, urllib.request, urllib.error, zipfile

FEED = "https://nedlasting.geonorge.no/geonorge/ATOM-feeds/DTM10-2021UTM33_AtomFeedTIFF.xml"
HEADERS = {"User-Agent": "grand-tour-norway-bake"}
PAUSE = 2.0


def fetch(url, dest=None, tries=6):
    for i in range(tries):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=300) as r:
                if dest is None:
                    return r.read()
                with open(dest + ".part", "wb") as f:
                    while chunk := r.read(1 << 20):
                        f.write(chunk)
                os.replace(dest + ".part", dest)
                return dest
        except urllib.error.HTTPError as e:
            if e.code in (403, 429):
                sys.exit(f"stopped: HTTP {e.code} on {url}")
            wait = min(600, 10 * 2 ** i)
        except (urllib.error.URLError, TimeoutError, ConnectionError, OSError) as e:
            wait = min(600, 10 * 2 ** i)
        print(f"  retry in {wait}s: {url}", flush=True)
        time.sleep(wait)
    raise RuntimeError(f"giving up on {url}")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/raw/dtm10"))
    a = ap.parse_args()
    zdir = os.path.join(a.out, "zip")
    os.makedirs(zdir, exist_ok=True)
    feed = fetch(FEED).decode("utf-8")
    urls = sorted(set(re.findall(r'href="(https://[^"]+_TIFF\.zip)"', feed)))
    print(f"{len(urls)} sheets", flush=True)
    t0, got, failed = time.time(), 0, []
    for n, url in enumerate(urls):
        dest = os.path.join(zdir, url.rsplit("/", 1)[1])
        if os.path.exists(dest):
            continue
        try:
            fetch(url, dest)
            zipfile.ZipFile(dest).testzip()
        except Exception as e:   # one sheet failing waits for the next run; the others go on
            failed.append(url)
            print(f"  FAILED {url}: {e}", flush=True)
            if os.path.exists(dest):
                os.remove(dest)
            continue
        got += 1
        print(f"{n + 1}/{len(urls)} {os.path.basename(dest)} {os.path.getsize(dest) / 1e6:.0f} MB, {time.time() - t0:.0f}s", flush=True)
        time.sleep(PAUSE)
    print(f"done: {got} new, {len(failed)} failed", flush=True)
    if not failed:
        open(os.path.join(a.out, "DONE"), "w").write(time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()))


if __name__ == "__main__":
    main()
