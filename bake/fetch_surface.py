#!/usr/bin/env python3
"""
Kartverket's surface model (NHM DOM, CC BY 4.0) at 1 m, only for the 256 m tiles with a house in them (OSM outlines, the bundle's osm cells) and only
where bake_fine.py has fetched the ground: towns, airports, tourist routes, main roads. Owner, 2026-12-22: "finding houses on OSM data, downloading
the dtm tiles with houses and only process those", "1m". Pause, format and stop rules of bake_fine.py; the order is its order: towns first.
Answers in raw/dom1/<i>_<j>_<w>x<h>.nc.gz (the south-west tile, the size in tiles); a second run asks only for what is missing. Then bake_houses.py.

Usage:  python3 -I bake/fetch_surface.py --data <bundle> --plan
        python3 -I bake/fetch_surface.py --data <bundle> --max-mb 4000 [--limit 12: a size sample]
"""
import argparse, glob, json, os, random, sys, time
from concurrent.futures import ProcessPoolExecutor
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
import bake_fine as bf, gtnd

M = bf.TILE   # pixels per tile side


def house_tiles(job):
    """The tiles touched by the box of a building of one osm cell."""
    from pyproj import Transformer
    data, path = job
    layers = gtnd.read_cell(open(path, "rb").read())
    if "osmb" not in layers:
        return set()
    dicts = {"osmb": json.load(open(os.path.join(data, "dict", "osmb.json"), encoding="utf-8"))}
    lon, lat = [], []
    for o in gtnd.decode_layer(layers["osmb"], dicts)[1]:
        if "building" in o.attrs and o.parts:
            p = np.array([q[:2] for _, pts in o.parts for q in pts])
            for x in (p[:, 0].min(), p[:, 0].max()):
                for y in (p[:, 1].min(), p[:, 1].max()):
                    lon.append(x)
                    lat.append(y)
    if not lon:
        return set()
    e, n = (np.array(v).reshape(-1, 4) for v in Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True).transform(lon, lat))
    box = np.floor(np.stack([e.min(1) - 2, n.min(1) - 2, e.max(1) + 2, n.max(1) + 2], 1) / M).astype(int)
    return {(i, j) for x0, y0, x1, y1 in box.tolist() for i in range(x0, x1 + 1) for j in range(y0, y1 + 1)}


def fetch(win, path, left):
    """bake_fine.fetch for 1 m pixels whose edges are the tiles' edges."""
    i, j, w, h = win
    url, read, wh = bf.WCS, bf.read_nc, (w * M, h * M)
    bf.WCS = (url.replace("hoyde-dtm-nhm", "hoyde-dom-nhm").replace("nhm_dtm_topo", "nhm_dom_topo")
              .format(x0=i * M, y0=j * M, x1=(i + w) * M, y1=(j + h) * M, w=wh[0], h=wh[1]))
    bf.read_nc = lambda body, *_: read(body, *wh)
    try:
        return bf.fetch(win, path, left)
    finally:
        bf.WCS, bf.read_nc = url, read


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--data", required=True)
    ap.add_argument("--max-mb", type=float, default=0)
    ap.add_argument("--pause", type=float, default=1.0)
    ap.add_argument("--plan", action="store_true")
    ap.add_argument("--limit", type=int, default=0, help="only this many windows, spread over the list")
    a = ap.parse_args()
    a.pilot = False
    out = os.path.join(a.raw, "dom1")
    os.makedirs(out, exist_ok=True)
    ground = set(bf.kept(a.raw))
    cells = {(i // 32, j // 32) for i, j in ground}
    jobs = [(a.data, p) for p in (os.path.join(a.data, "osm", f"{i}_{j}.gtnd") for i, j in sorted(cells)) if os.path.exists(p)]
    with ProcessPoolExecutor(6) as pool:
        tiles = set().union(*pool.map(house_tiles, jobs, chunksize=8)) & ground
    have = set()
    for f in os.listdir(out):
        if f.endswith(".nc.gz"):
            i, j, size = f[:-6].rsplit("_", 2)
            w, h = map(int, size.split("x"))
            have |= {(int(i) + x, int(j) + y) for x in range(w) for y in range(h)}
    rank = {}
    for _, _, ts in bf.tile_groups(a):
        for t in ts:
            rank.setdefault(t, len(rank))
    todo = bf.windows(tiles - have)
    todo.sort(key=lambda w: min(rank.get((w[0] + x, w[1] + y), 1 << 60) for x in range(w[2]) for y in range(w[3])))
    print(f"{len(tiles)} tiles with houses in the ground fetched, {len(tiles - have)} to fetch in {len(todo)} windows", flush=True)
    if a.plan:
        return
    if a.limit:
        todo = random.Random(1).sample(todo, min(a.limit, len(todo)))
    cap, wire, t0, n, got = a.max_mb * 1e6, 0, time.time(), 0, 0
    try:
        for n, win in enumerate(todo, 1):
            if wire + win[2] * win[3] * M * M * 4 > cap:
                raise bf.Stop(f"byte cap --max-mb {a.max_mb:g}")
            wire += fetch(win, os.path.join(out, f"{win[0]}_{win[1]}_{win[2]}x{win[3]}.nc.gz"), cap - wire)
            got += win[2] * win[3]
            if n % 20 == 0 or n == len(todo):
                print(f"{n}/{len(todo)} windows, {got} tiles, {wire / 1e6:.1f} MB, {time.time() - t0:.0f} s", flush=True)
            time.sleep(a.pause)
    except bf.Stop as e:
        print(f"STOPPED: {e}. Run again for the rest.")
        sys.exit(1)


if __name__ == "__main__":
    main()
