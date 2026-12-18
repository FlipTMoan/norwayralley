#!/usr/bin/env python3
"""
Tree canopy along the roads from Kartverket's DOM − DTM (hoydedata.no WCS, CC BY 4.0), STREAMED at 2 m → group "canopy" (.gtch, the
format of bake_canopy.py: per 16 m cell cover % and p90 canopy height in 0.25 m, 255 = not measured)
(tasks/plan_20261217_building_heights.md §8, 2026-12-18; trial: main roads in Vestfold, 200 m each side).

Corridor: the 16 m cells (512 × 512 per 8 km bundle cell) whose centre lies within --corridor m of a main road (bundle layer roads:
motorway … tertiary and their links; --roads public adds unclassified / residential / living_street) and inside the area.
Windows: 512 m squares on the bundle grid (32 × 32 cells), each cropped to the box of its corridor cells; DOM and DTM fetched at
--res m (WCS WIDTH / HEIGHT = size / res, the server's nearest neighbour). CHM = DOM − DTM; buildings (+1.5 m), water and roads /
railways (half width + 1.5 m) left out as bake_canopy.exclusion does (the same tags and widths, each cell's shapes read once);
per corridor cell bake_canopy.cell_stats() unchanged. Per window the 32 × 32 cover / height bytes go to sqlite (resumable), the
window's files are deleted; `write` puts them into canopy/<i>_<j>.gtch (+ manifest group "canopy") of a test output folder.

Polite and checked as bake_building_heights_stream.py (its Net: 1–2 requests in flight, pause, gzip, back-off, Kartverket's quota
answer stops the run, byte cap). Downloads are untrusted: their own folder, georeference read back and checked, python3 -I.

Usage:
  python3 -I bake/bake_canopy_stream.py plan --county Vestfold                  (no download: windows, pixels, bytes estimate)
  python3 -I bake/bake_canopy_stream.py run --county Vestfold --db …/canopy/vestfold.sqlite --raw …/canopy/raw --max-mb 1200
  python3 -I bake/bake_canopy_stream.py run --box e0,n0,e1,n1 --source local:<dir of 1 m tiles>   (check, no download)
  python3 -I bake/bake_canopy_stream.py stats|write --db … [--out <folder>]
  python3 -I bake/bake_canopy_stream.py --selftest
"""
import argparse, glob, json, math, os, random, re, sqlite3, subprocess, sys, threading, time
from concurrent.futures import ThreadPoolExecutor
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd
import bake_canopy as bc
import bake_building_heights_stream as st

CELL, PX, N, NODATA = bc.CELL, bc.PX, bc.N, bc.NODATA     # 8192 m, 16 m, 512, 255
SQ = 512                                                 # m, a window's square (--square; 256 in the Vestfold trial: 15 % fewer bytes)
MAIN = {"motorway", "trunk", "primary", "secondary", "tertiary", "motorway_link", "trunk_link", "primary_link", "secondary_link",
        "tertiary_link"}
PUBLIC = MAIN | {"unclassified", "residential", "living_street"}
WCS = st.WCS


# ---------------------------------------------------------------- bundle shapes ----------------------------------------------------

def _gd(data, hd):
    return {hd["gdict"]: json.load(open(os.path.join(data, "dict", hd["gdict"] + ".json")))} if hd.get("gdict") else {}


def cell_objects(data, i, j, group, layers):
    p = os.path.join(data, group, f"{i}_{j}.gtnd")
    if not os.path.exists(p):
        return []
    L = gtnd.read_cell(open(p, "rb").read())
    out = []
    for ly in layers:
        if ly not in L:
            continue
        r = gtnd._Reader(L[ly]); n = r.uvar(); hd = json.loads(bytes(r.bytes(n)))
        _, objs = gtnd.decode_layer(L[ly], _gd(data, hd))
        out += [(ly, o) for o in objs]
    return out


def utm_parts(o):
    parts = []
    for role, pts in o.parts:
        if len(pts) < 2:
            continue
        xs, ys = st.to_utm().transform([p[0] for p in pts], [p[1] for p in pts])
        parts.append((role, list(zip(xs, ys))))
    return parts


def exclusion_shapes(data, i, j):
    """The shapes bake_canopy.exclusion() burns (same tags, same widths), for the objects stored in cell (i, j)."""
    import shapely
    out = []
    for group, layers in (("osm", ("osmb", "osml", "osmw")), ("roads", ("roads", "roadx"))):
        for ly, o in cell_objects(data, i, j, group, layers):
            t = o.attrs
            if ly == "osmb":
                want = "building" in t and t.get("building") != "roof"
            elif ly in ("osml", "osmw"):
                want = t.get("natural") == "water" or t.get("waterway") in ("river", "stream", "canal", "riverbank")
            else:
                want = (t.get("highway") or t.get("railway")) is not None and t.get("tunnel") is None
            if not want:
                continue
            parts = utm_parts(o)
            if not parts:
                continue
            try:
                if o.gtype in (gtnd.POLYGON, gtnd.MULTIPOLYGON, gtnd.RELATION) and ly != "roads" and ly != "roadx" or (ly == "roadx" and o.gtype != gtnd.LINESTRING):
                    outer = [pts for role, pts in parts if role == 0 and len(pts) >= 4]
                    inner = [pts for role, pts in parts if role == 1 and len(pts) >= 4]
                    for ring in outer:
                        g = shapely.Polygon(ring, [h for h in inner if shapely.Polygon(ring).contains(shapely.Point(h[0]))])
                        out.append(((ly, o.gtype, o.id), g.buffer(bc.GROW if ly == "osmb" else 0.5)))
                else:
                    try:
                        half = float(str(t.get("width", "")).replace("m", "").strip()) / 2
                    except ValueError:
                        half = (bc.ROAD_HALF.get(t.get("highway"), 2.0 if t.get("railway") else 2.5) if ly in ("roads", "roadx")
                                else {"river": 6, "canal": 5}.get(t.get("waterway"), 1.0))
                    for _, pts in parts:
                        out.append(((ly, o.gtype, o.id), shapely.LineString(pts).buffer(half + (bc.GROW if ly in ("roads", "roadx") else 0.5))))
            except Exception:
                continue
    return out


def road_lines(data, i, j, kinds):
    import shapely
    return [((o.gtype, o.id), shapely.LineString(p)) for ly, o in cell_objects(data, i, j, "roads", ("roads",))
            if o.attrs.get("highway") in kinds for _, p in utm_parts(o) if len(p) >= 2]


_LINES = {}


def corridor(data, i, j, kinds, dist, inside):
    """512 × 512 bool (row 0 = south) of the 16 m cells of (i, j) whose centre lies within dist of a road of kinds and inside the area."""
    import shapely
    seen, lines = set(), []
    for di in (-1, 0, 1):
        for dj in (-1, 0, 1):
            key = (i + di, j + dj, tuple(sorted(kinds)))
            if key not in _LINES:
                if len(_LINES) > 64:
                    _LINES.clear()
                _LINES[key] = road_lines(data, i + di, j + dj, kinds)
            for k, g in _LINES[key]:
                if k not in seen:
                    seen.add(k); lines.append(g)
    m = np.zeros((N, N), bool)
    if not lines:
        return m
    gx, gy = np.meshgrid(i * CELL + (np.arange(N) + 0.5) * PX, j * CELL + (np.arange(N) + 0.5) * PX)
    pts = shapely.points(gx.ravel(), gy.ravel())
    hit = np.unique(shapely.STRtree(lines).query(pts, predicate="dwithin", distance=dist)[0])
    m.ravel()[hit] = True
    if m.any():
        m &= inside(gx, gy)
    return m


def windows_of(i, j, corr):
    """[(wid, box (x0, y0, x1, y1) m on the 16 m grid, (r0, c0) of the square in the cell grid)] of a cell's corridor."""
    out = []
    k = SQ // PX
    for r0 in range(0, N, k):
        for c0 in range(0, N, k):
            sub = corr[r0:r0 + k, c0:c0 + k]
            if not sub.any():
                continue
            rows, cols = np.nonzero(sub.any(1))[0], np.nonzero(sub.any(0))[0]
            box = (i * CELL + (c0 + cols[0]) * PX, j * CELL + (r0 + rows[0]) * PX,
                   i * CELL + (c0 + cols[-1] + 1) * PX, j * CELL + (r0 + rows[-1] + 1) * PX)
            out.append((f"{i}_{j}:{r0 // k}_{c0 // k}", tuple(int(v) for v in box), (r0, c0)))
    return out


# ---------------------------------------------------------------- one window -------------------------------------------------------

def read_raster(path, box, res):
    """Float32 array (row 0 = north) of a window file; its georeference must be the asked box at res m."""
    x0, y0, x1, y1 = box
    out = path + ".bin"
    subprocess.run(["gdal_translate", "-q", "-of", "ENVI", "-ot", "Float32", path, out], check=True)
    hdr = open(out[:-4] + ".hdr").read() if os.path.exists(out[:-4] + ".hdr") else open(path + ".hdr").read()
    w = int(re.search(r"samples\s*=\s*(\d+)", hdr).group(1))
    h = int(re.search(r"lines\s*=\s*(\d+)", hdr).group(1))
    mi = [s.strip() for s in re.search(r"map info\s*=\s*\{([^}]*)\}", hdr).group(1).split(",")]
    if (w, h) != ((x1 - x0) // res, (y1 - y0) // res) or (float(mi[3]), float(mi[4])) != (x0, y1) or (float(mi[5]), float(mi[6])) != (res, res):
        raise ValueError(f"window {box}: the file says {w}×{h} at ({mi[3]}, {mi[4]}) px {mi[5]}")
    v = np.fromfile(out, "<f4")
    if v.size != w * h:
        raise ValueError(f"window {box}: {v.size} values")
    v = v.reshape(h, w)
    v[(v < -500) | (v > 3000)] = np.nan
    return v


def burn(mask, geom, x0, y1, res):
    """Mark the pixels (row 0 = north edge y1, res m) whose centre lies in geom (bake_canopy.exclusion's burn at any resolution)."""
    import shapely
    H, W = mask.shape
    a, b, c, d = geom.bounds
    c0, c1 = max(0, int(math.floor((a - x0) / res))), min(W, int(math.ceil((c - x0) / res)))
    r0, r1 = max(0, int(math.floor((y1 - d) / res))), min(H, int(math.ceil((y1 - b) / res)))
    if c0 >= c1 or r0 >= r1:
        return
    gx, gy = np.meshgrid(x0 + (np.arange(c0, c1) + 0.5) * res, y1 - (np.arange(r0, r1) + 0.5) * res)
    mask[r0:r1, c0:c1] |= shapely.contains_xy(geom, gx, gy)


def measure(args):
    """(wid, cover bytes, height bytes, seconds) of one window: CHM, masks, bake_canopy.cell_stats per corridor cell."""
    wid, raw, box, res, shapes, sq_origin, corr_sub = args
    t = time.time()
    dp, tp = st.window_files(raw, wid)
    chm = read_raster(dp, box, res) - read_raster(tp, box, res)
    excl = np.zeros(chm.shape, bool)
    x0, y0, x1, y1 = box
    for g in shapes:
        burn(excl, g, x0, y1, res)
    k, p = SQ // PX, PX // res
    cover = np.full((k, k), NODATA, np.uint8)
    height = np.full((k, k), NODATA, np.uint8)
    sx, sy = sq_origin
    H = chm.shape[0]
    for r, c in zip(*np.nonzero(corr_sub)):
        cx0, cy0 = sx + c * PX, sy + r * PX          # the 16 m cell's south-west corner
        col, row = (cx0 - x0) // res, H - (cy0 - y0) // res - p
        if col < 0 or row < 0 or col + p > chm.shape[1] or row + p > H:
            continue
        cover[r, c], height[r, c] = bc.cell_stats(chm[row:row + p, col:col + p], excl[row:row + p, col:col + p])
    return wid, cover.tobytes(), height.tobytes(), time.time() - t


# ---------------------------------------------------------------- commands ---------------------------------------------------------

SCHEMA = """
create table if not exists windows(id text primary key, cell text, x0 int, y0 int, x1 int, y1 int, ncells int, status text, bytes int,
  requests int, errors int, t_fetch real, t_measure real, at text, cover blob, height blob);
create table if not exists cells(id text primary key, windows int, corridor_cells int, at text);
create table if not exists events(at text, what text);
create table if not exists meta(k text primary key, v text);
"""


def area_cells(a):
    """(cells, inside(xs, ys) vectorised) for --county / --box."""
    import shapely
    if a.box:
        x0, y0, x1, y1 = (float(v) for v in a.box.split(","))
        inside = lambda gx, gy: (gx >= x0) & (gx < x1) & (gy >= y0) & (gy < y1)
        b = (x0, y0, x1, y1)
    else:
        g = json.load(open(a.counties))
        f = [f for f in g["features"] if f["properties"].get("name") == a.county]
        if not f:
            raise SystemExit(f"no county {a.county}")
        shape = shapely.geometry.shape(f[0]["geometry"])
        shapely.prepare(shape)
        inside = lambda gx, gy: shapely.contains_xy(shape, gx, gy)
        b = shape.bounds
    cells = [(i, j) for i in range(int(b[0] // CELL), int(b[2] // CELL) + 1) for j in range(int(b[1] // CELL), int(b[3] // CELL) + 1)
             if os.path.exists(os.path.join(a.data, "roads", f"{i}_{j}.gtnd"))]
    random.Random(1218).shuffle(cells)
    return cells, inside


def cmd_plan(a):
    cells, inside = area_cells(a)
    kinds = PUBLIC if a.roads == "public" else MAIN
    nw = ncor = px = 0
    for i, j in cells:
        corr = corridor(a.data, i, j, kinds, a.corridor, inside)
        ws = windows_of(i, j, corr)
        nw += len(ws)
        ncor += int(corr.sum())
        px += sum((b[2] - b[0]) * (b[3] - b[1]) for _, b, _ in ws) // (a.res * a.res)
    est = px * 2 * 4 * 0.863
    print(f"plan {a.county or a.box} {a.roads} ±{a.corridor} m at {a.res} m: {len(cells)} cells, {ncor} corridor cells "
          f"({ncor * PX * PX / 1e6:.0f} km²), {nw} windows ({2 * nw} requests), {px / 1e6:.1f} Mpx a product, "
          f"~{est / 1e6:.0f} MB download (× 0.863 as the building trial)")


def cmd_run(a):
    import multiprocessing, shapely
    os.makedirs(a.raw, exist_ok=True)
    db = sqlite3.connect(a.db)
    db.executescript(SCHEMA)
    logf = open(a.db + ".log", "a")

    def log(s):
        line = f"{st.now()} {s}"
        print(line, flush=True)
        logf.write(line + "\n"); logf.flush()
    params = json.dumps({"res": a.res, "corridor": a.corridor, "roads": a.roads, "sq": SQ})
    had = db.execute("select v from meta where k = 'plan'").fetchone()
    if had and had[0] != params:
        raise SystemExit(f"{a.db} was planned with {had[0]}, not {params}")
    db.execute("insert or replace into meta values ('plan', ?)", (params,))
    pool = multiprocessing.get_context("fork").Pool(a.jobs)
    cells, inside = area_cells(a)
    kinds = PUBLIC if a.roads == "public" else MAIN
    done_bytes = db.execute("select coalesce(sum(bytes), 0) from windows").fetchone()[0]
    net = st.Net(a.inflight, a.pause, a.max_mb * 1e6 - done_bytes, log=log)
    local = a.source.startswith("local:")
    log(f"run: {len(cells)} cells, {a.roads} roads ±{a.corridor} m at {a.res} m, source {a.source}, {done_bytes / 1e6:.1f} MB already, "
        f"cap {a.max_mb} MB")
    db.execute("insert into events values (?, ?)", (st.now(), f"start {a.source} cells {len(cells)}"))
    db.commit()
    fx = ThreadPoolExecutor(a.inflight)
    shape_cache = {}

    def shapes_near(i, j):
        """Exclusion shapes of the 3 × 3 cells round (i, j), each object once, in an STRtree."""
        for di in (-1, 0, 1):
            for dj in (-1, 0, 1):
                if (i + di, j + dj) not in shape_cache:
                    shape_cache[(i + di, j + dj)] = exclusion_shapes(a.data, i + di, j + dj)
        for k in [k for k in shape_cache if abs(k[0] - i) > 1 or abs(k[1] - j) > 1]:
            del shape_cache[k]
        geoms = [g for di in (-1, 0, 1) for dj in (-1, 0, 1) for _, g in shape_cache[(i + di, j + dj)]]   # a shape stored in two
        return geoms, shapely.STRtree(geoms)                                                               # cells burns the same pixels

    t_run, stopped = time.time(), None
    for ci, (i, j) in enumerate(cells):
        cid = f"{i}_{j}"
        if db.execute("select 1 from cells where id = ?", (cid,)).fetchone():
            continue
        corr = corridor(a.data, i, j, kinds, a.corridor, inside)
        ws = windows_of(i, j, corr)
        done = {r[0] for r in db.execute("select id from windows where cell = ? and status = 'done'", (cid,))}
        todo = [w for w in ws if w[0] not in done]
        log(f"cell {cid} ({ci + 1}/{len(cells)}): {int(corr.sum())} corridor cells, {len(ws)} windows, {len(todo)} to do")
        if todo:
            geoms, tree = shapes_near(i, j)
        results, lock, busy = [], threading.Lock(), [0]

        def add(*r):
            with lock:
                results.append(r)

        def fetch(wid, box, origin):
            dp, tp = st.window_files(a.raw, wid)
            t, s = time.time(), (0, 0, 0)
            x0, y0, x1, y1 = box
            try:
                if local:
                    for prod, path in (("dom", dp), ("dtm", tp)):
                        vrt = os.path.join(a.raw, f"local_{prod}.vrt")
                        if not os.path.exists(vrt):
                            subprocess.run(["gdalbuildvrt", "-q", "-vrtnodata", "-99999", vrt] +
                                           sorted(glob.glob(os.path.join(a.source[6:], f"*_{prod}_*_*.tif"))), check=True)
                        subprocess.run(["gdal_translate", "-q", "-r", "near", "-tr", str(a.res), str(a.res), "-projwin", str(x0), str(y1),
                                        str(x1), str(y0), vrt, path], check=True)
                else:
                    w, h = (x1 - x0) // a.res, (y1 - y0) // a.res
                    for prod, path in (("dom", dp), ("dtm", tp)):
                        body, s2 = net.get(WCS.format(p=prod, x0=x0, y0=y0, x1=x1, y1=y1, w=w, h=h), w * h * 4 + 4096)
                        with open(path, "wb") as f:
                            f.write(body)
                        s = tuple(u + v for u, v in zip(s, s2))
            except Exception as e:
                add(wid, box, (*s, time.time() - t), None, e)
                return
            sq = (i * CELL + origin[1] * PX, j * CELL + origin[0] * PX)
            k = SQ // PX
            sub = corr[origin[0]:origin[0] + k, origin[1]:origin[1] + k]
            near = [geoms[q] for q in tree.query(shapely.box(*box))]
            stats = (*s, time.time() - t)
            pool.apply_async(measure, ((wid, a.raw, box, a.res, near, sq, sub),),
                             callback=lambda res, wid=wid, box=box, stats=stats: add(wid, box, stats, res, None),
                             error_callback=lambda e, wid=wid, box=box, stats=stats: add(wid, box, stats, None, e))

        def drain():
            nonlocal stopped
            with lock:
                batch = results[:]
                results.clear()
            for wid, box, (nb, nr, ne, tf), res, err in batch:
                st.remove_window(a.raw, wid)
                busy[0] -= 1
                if isinstance(err, st.Stop):
                    stopped = str(err)
                    continue
                status, cv, ht, tm = ("error", None, None, 0) if err is not None else ("done", res[1], res[2], res[3])
                if err is not None:
                    log(f"  window {wid}: failed: {type(err).__name__}: {err}")
                ncells = int((np.frombuffer(cv, np.uint8) != NODATA).sum()) if cv else 0
                db.execute("insert or replace into windows values (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                           (wid, cid, *box, ncells, status, nb, nr, ne, tf, tm, st.now(), cv, ht))
            if batch:
                db.commit()

        for wid, box, origin in todo:
            if net.stop or stopped:
                break
            while busy[0] >= a.queue:
                drain(); time.sleep(0.05)
            busy[0] += 1
            fx.submit(fetch, wid, box, origin)
            drain()
        while busy[0] > 0:
            drain(); time.sleep(0.1)
        ndone = db.execute("select count(*) from windows where cell = ? and status = 'done'", (cid,)).fetchone()[0]
        if not (net.stop or stopped) and ndone == len(ws):
            db.execute("insert or replace into cells values (?,?,?,?)", (cid, len(ws), int(corr.sum()), st.now()))
            db.commit()
        log(f"  cell {cid} end: {net.bytes / 1e6:.1f} MB, {net.requests} requests, {net.errors} errors, {net.throttles} quota answers, "
            f"{time.time() - t_run:.0f} s")
        if net.stop or stopped:
            stopped = stopped or net.stop
            break
    fx.shutdown(wait=True)
    pool.close(); pool.join()
    db.execute("insert into events values (?, ?)", (st.now(), f"end {stopped or 'complete'} bytes {net.bytes} requests {net.requests} "
                                                     f"errors {net.errors} throttles {net.throttles} seconds {time.time() - t_run:.0f}"))
    db.commit()
    log(f"run end: {stopped or 'complete'}; {net.bytes / 1e6:.1f} MB, {net.requests} requests, {net.errors} errors, "
        f"{net.throttles} quota answers, {time.time() - t_run:.0f} s")


def assemble(db):
    """{(i, j): (cover 512², height 512²)} from the done windows (row 0 = south); the square size from the db's plan."""
    grids = {}
    m = db.execute("select v from meta where k = 'plan'").fetchone()
    k = (json.loads(m[0]).get("sq", 512) if m else 512) // PX
    for wid, cv, ht in db.execute("select id, cover, height from windows where status = 'done'"):
        cid, sq = wid.split(":")
        i, j = (int(v) for v in cid.split("_"))
        r, c = (int(v) for v in sq.split("_"))
        g = grids.setdefault((i, j), (np.full((N, N), NODATA, np.uint8), np.full((N, N), NODATA, np.uint8)))
        g[0][r * k:(r + 1) * k, c * k:(c + 1) * k] = np.frombuffer(cv, np.uint8).reshape(k, k)
        g[1][r * k:(r + 1) * k, c * k:(c + 1) * k] = np.frombuffer(ht, np.uint8).reshape(k, k)
    return grids


def cmd_stats(a):
    db = sqlite3.connect(a.db)
    q = lambda s: db.execute(s).fetchone()
    n, by, rq, er, tf, tm, px = q("select count(*), sum(bytes), sum(requests), sum(errors), sum(t_fetch), sum(t_measure), "
                                  "sum((x1-x0)*(y1-y0)) from windows where status = 'done'")
    ne = q("select count(*) from windows where status = 'error'")[0]
    print(f"windows {n} done, {ne} error; {(by or 0) / 1e6:.1f} MB, {rq} requests, {er} retried errors; {px / 1e6:.0f} km² of windows")
    grids = assemble(db)
    cv = np.concatenate([g[0][g[0] != NODATA] for g in grids.values()]) if grids else np.zeros(0)
    ht = np.concatenate([g[1][g[0] != NODATA] for g in grids.values()]) if grids else np.zeros(0)
    if len(cv):
        f = cv >= 30
        print(f"corridor cells measured {len(cv)} ({len(cv) * 256 / 1e6:.0f} km²): cover mean {cv.mean():.1f} %, ≥ 30 % in {100 * f.mean():.0f} %, "
              f"< 5 % in {100 * (cv < 5).mean():.0f} %; p90 height (cells ≥ 30 %) median {np.median(ht[f]) * 0.25:.1f} m, "
              f"p10–p90 {np.quantile(ht[f], .1) * 0.25:.1f}–{np.quantile(ht[f], .9) * 0.25:.1f} m")
        print(f"per km² of corridor: {(by or 0) / (len(cv) * 256 / 1e6) / 1e6:.2f} MB, requests {rq / (len(cv) * 256 / 1e6):.1f}")
    for at, w in db.execute("select * from events"):
        print(f"  {at} {w}")


def cmd_write(a):
    if os.path.realpath(a.out).startswith(os.path.realpath(a.data)):
        raise SystemExit("--out must not be inside --data")
    db = sqlite3.connect(a.db)
    grids = assemble(db)
    os.makedirs(os.path.join(a.out, "canopy"), exist_ok=True)
    total = known = 0
    for (i, j), (cv, ht) in sorted(grids.items()):
        total += bc.write_gtch(os.path.join(a.out, "canopy", f"{i}_{j}.gtch"), cv, ht)
        known += int((cv != NODATA).sum())
    man = {"groups": {"canopy": {"layers": ["canopy"], "cells": sorted(f"{i}_{j}" for i, j in grids)}}, "stamps": {"canopy": "dom2"},
           "sources": {"canopy": "Kartverket DOM/DTM (hoydedata.no WCS, CC BY 4.0), streamed at 2 m along main roads, " + st.now()}}
    json.dump(man, open(os.path.join(a.out, "manifest.canopy.json"), "w"), indent=1)
    print(f"canopy: {len(grids)} cells, {total} bytes, {known} measured 16 m cells ({total / max(known, 1):.2f} B per measured cell); "
          f"manifest fragment manifest.canopy.json (merge into a test bundle's manifest)")


def selftest():
    import shapely
    # Corridor windows: a road along one row of squares; boxes on the 16 m grid, cropped to the corridor.
    corr = np.zeros((N, N), bool)
    corr[40:60, :100] = True
    ws = windows_of(30, 800, corr)
    assert len(ws) == 4 and all((b[2] - b[0]) % PX == 0 and (b[3] - b[1]) % PX == 0 for _, b, _ in ws), ws
    assert ws[0][1][1] == 800 * CELL + 40 * PX and ws[0][1][3] == 800 * CELL + 60 * PX, ws[0]
    # One window: forest west half 20 m, field east, a house; 2 m pixels.
    res, box = 2, (0, 0, 64, 32)
    chm = np.zeros((16, 32), np.float32)
    chm[:, :8] = 20.0
    chm[:, 16:] = 0.2
    chm[4:8, 20:24] = 8.0                      # a house …
    excl = np.zeros(chm.shape, bool)
    burn(excl, shapely.box(40, 16, 48, 24), 0, 32, res)   # … left out by its footprint
    assert excl[4:8, 20:24].all() and excl.sum() == 16, excl.sum()
    sub = np.zeros((32, 32), bool); sub[:2, :4] = True
    k, p = SQ // PX, PX // res
    cover = np.full((k, k), NODATA, np.uint8); height = cover.copy()
    for r, c in zip(*np.nonzero(sub)):
        col, row = c * PX // res, 16 - r * PX // res - p
        cover[r, c], height[r, c] = bc.cell_stats(chm[row:row + p, col:col + p], excl[row:row + p, col:col + p])
    assert cover[0, 0] == 100 and abs(height[0, 0] * 0.25 - 20) < 0.3, (cover[:2, :4], height[:2, :4])
    assert cover[0, 1] == 0 and cover[0, 2] == 0 and cover[0, 3] == 0, cover[:2, :4]
    assert cover[5, 5] == NODATA
    print("bake_canopy_stream self-test ok")


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[1])
    ap.add_argument("cmd", nargs="?", choices=["plan", "run", "stats", "write"])
    ap.add_argument("--data", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--county")
    ap.add_argument("--counties", default=st.COUNTIES)
    ap.add_argument("--box")
    ap.add_argument("--roads", default="main", choices=["main", "public"])
    ap.add_argument("--corridor", type=float, default=200.0)
    ap.add_argument("--res", type=int, default=2, choices=[1, 2, 4])
    ap.add_argument("--db", default="/media/pc/SSD2/dom-stream/canopy/canopy.sqlite")
    ap.add_argument("--raw", default="/media/pc/SSD2/dom-stream/canopy/raw")
    ap.add_argument("--source", default="wcs")
    ap.add_argument("--max-mb", type=float, default=1200)
    ap.add_argument("--inflight", type=int, default=2, choices=[1, 2])
    ap.add_argument("--pause", type=float, default=0.1)
    ap.add_argument("--jobs", type=int, default=5)
    ap.add_argument("--queue", type=int, default=8)
    ap.add_argument("--out")
    ap.add_argument("--selftest", action="store_true")
    ap.add_argument("--square", type=int, default=512, choices=[128, 256, 512], help="m, the window grid")
    a = ap.parse_args()
    global SQ
    SQ = a.square
    if a.selftest:
        return selftest()
    if not a.cmd:
        ap.error("a command or --selftest")
    if a.cmd in ("plan", "run") and not (a.county or a.box):
        ap.error("--county or --box")
    {"plan": cmd_plan, "run": cmd_run, "stats": cmd_stats, "write": cmd_write}[a.cmd](a)


if __name__ == "__main__":
    main()
