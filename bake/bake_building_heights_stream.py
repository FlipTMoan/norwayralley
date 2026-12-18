#!/usr/bin/env python3
"""
Building heights and roof shapes from Kartverket's DOM − DTM 1 m, STREAMED (tasks/plan_20261217_building_heights.md §7, 2026-12-17):
no tiles are downloaded first. Per 8 km bundle cell (the work unit), the OSM buildings (layer osmb) whose centroid lies in the cell
and in the chosen area are grouped into small WCS windows (their footprint boxes + 2 m, merged while one larger window costs less than
two requests; at most --max-side m a side). Per window: GET the DOM over the window and the DTM over the box of the buildings'
centroids ± 2 m, measure every building with bake_building_heights.measure() / analyse() UNCHANGED, store the results, delete the
window's files. A few MB of rasters on disk at any time.

Resumable (sqlite: every finished window, every building's result), polite (--inflight 1–2 requests, a pause between requests,
gzip, back-off on errors; Kartverket's quota answer — an XML "Overforbruk … (429)" with HTTP 200 — or HTTP 429 / 403 backs off and,
repeated, stops the run), with a byte cap. Records bytes, requests, errors and seconds per window.

Ground under a building: as measure() — the DTM at the centroid and its four neighbours. Only when all five are missing does
measure() fall back to the DTM median under the footprint; this script's DTM window holds the centroids only, so there the building
is skipped instead (sea / no-data edges; none in the Lillehammer check).

Downloaded files are untrusted: they go to --raw (their own folder), are checked (TIFF magic, size cap, the georeference read back
through `gdal_translate -of ENVI` must equal the asked window) and read with numpy only; run this with python3 -I.

Usage:
  plan only (no download; windows, requests, pixels for an area or all of Norway):
    python3 -I bake/bake_building_heights_stream.py plan --county Vestfold [--cost 10000]
    python3 -I bake/bake_building_heights_stream.py plan --all
  run (download + measure):
    python3 -I bake/bake_building_heights_stream.py run --county Vestfold --db /media/pc/SSD2/dom-stream/vestfold.sqlite \\
        --raw /media/pc/SSD2/dom-stream/raw --max-mb 2000 --jobs 6
  check against local tiles (no download): --source local:<dir with <area>_<dom|dtm>_E_N.tif> --box e0,n0,e1,n1
  results:  stats --db …   export --db … --csv …   write --db … --out <test bundle dir> (never inside --data)
  python3 -I bake/bake_building_heights_stream.py --selftest
"""
import argparse, glob, gzip, json, math, os, random, re, sqlite3, subprocess, sys, threading, time, urllib.error, urllib.request
from concurrent.futures import ThreadPoolExecutor
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd
import bake_building_heights as bh

WCS = "https://wcs.geonorge.no/skwms1/wcs.hoyde-{p}-nhm-25833?service=WCS&version=1.0.0&request=GetCoverage" \
      "&Coverage=nhm_{p}_topo_25833&CRS=EPSG%3A25833&BBOX={x0},{y0},{x1},{y1}&WIDTH={w}&HEIGHT={h}&FORMAT=GeoTIFF"
UA = "GrandTourNorway-bake/1.0 (map data bake; building heights)"
MARGIN = 2            # m around the footprint boxes (--margin; measure() needs only the footprint's bounds inside the DOM window, so 0
                      # gives the same results with fewer pixels; the Vestfold trial ran with 2)
DTM_MARGIN = 2        # m around the centroids (measure() reads the centroid ± 1 m)
COUNTIES = "/media/pc/SSD2/dom-stream/input/counties.geojson"


class Throttled(Exception):
    pass


class Stop(Exception):
    pass


# ---------------------------------------------------------------- planning (pure) --------------------------------------------------

def win_of(items):
    """(DOM box, DTM box) of a list of (key, x0, y0, x1, y1, cx, cy): integer metres."""
    x0 = math.floor(min(i[1] for i in items)) - MARGIN
    y0 = math.floor(min(i[2] for i in items)) - MARGIN
    x1 = math.ceil(max(i[3] for i in items)) + MARGIN
    y1 = math.ceil(max(i[4] for i in items)) + MARGIN
    d = (math.floor(min(i[5] for i in items)) - DTM_MARGIN, math.floor(min(i[6] for i in items)) - DTM_MARGIN,
         math.ceil(max(i[5] for i in items)) + DTM_MARGIN, math.ceil(max(i[6] for i in items)) + DTM_MARGIN)
    return (x0, y0, x1, y1), d


def area(b):
    return (b[2] - b[0]) * (b[3] - b[1])


def plan(items, cost=10000, max_side=256):
    """
    Windows for buildings (key, x0, y0, x1, y1, cx, cy): a k-d split at the centroids' median along the longer side; a node is one
    window when that costs less than its halves' best (cost = DOM pixels + DTM pixels + 2 × cost per request) and its sides are at
    most max_side m (a single building is always one window). Returns [(dom box, dtm box, [items])], deterministic.
    """
    def best(its):
        dom, dtm = win_of(its)
        single = area(dom) + area(dtm) + 2 * cost
        fits = max(dom[2] - dom[0], dom[3] - dom[1]) <= max_side
        if len(its) == 1:
            return single, [(dom, dtm, its)]
        xs = [i[5] for i in its]
        ys = [i[6] for i in its]
        ax = 5 if max(xs) - min(xs) >= max(ys) - min(ys) else 6
        s = sorted(its, key=lambda i: (i[ax], i[0]))
        h = len(s) // 2
        c1, w1 = best(s[:h])
        c2, w2 = best(s[h:])
        if fits and single <= c1 + c2:
            return single, [(dom, dtm, its)]
        return c1 + c2, w1 + w2
    if not items:
        return []
    sys.setrecursionlimit(10000)
    return best(sorted(items, key=lambda i: i[0]))[1]


# ---------------------------------------------------------------- buildings of a cell ----------------------------------------------

_T = {}


def to_utm():
    if "t" not in _T:
        from pyproj import Transformer
        _T["t"] = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)
    return _T["t"]


def key_of(o):
    return -o.id if o.gtype == gtnd.RELATION else o.id


def home_cell(o):
    """
    The one cell that measures a building: the lowest of the cells bake_osm.cells_of put it in (its lon/lat box's corners in
    EPSG:25833), the copy bake_building_heights.py measured too (sorted cells, first seen; a building on a cell edge is stored in
    each cell, quantised against that cell's origin, so the copies differ by centimetres).
    """
    lons = [p[0] for _, pts in o.parts for p in pts]
    lats = [p[1] for _, pts in o.parts for p in pts]
    xs, ys = to_utm().transform([min(lons), max(lons), min(lons), max(lons)], [min(lats), min(lats), max(lats), max(lats)])
    return gtnd.cell_of(min(xs), min(ys), bh.CELL)


def cell_buildings(data, i, j, inside):
    """[(item, obj)] of the osmb buildings measured in cell (i, j) (home_cell) and inside(poly, box centre); item = (key, bounds…, cx, cy)."""
    path = os.path.join(data, "osm", f"{i}_{j}.gtnd")
    if not os.path.exists(path):
        return []
    layers = gtnd.read_cell(open(path, "rb").read())
    if "osmb" not in layers:
        return []
    if "gd" not in _T:
        _T["gd"] = {"osmb": json.load(open(os.path.join(data, "dict", "osmb.json")))}
    _, objs = gtnd.decode_layer(layers["osmb"], _T["gd"])
    out = []
    for o in objs:
        if "building" not in o.attrs:
            continue
        fp = bh.footprint(o, to_utm())
        if fp is None:
            continue
        outer, poly = fp
        c = bh.frame_of(outer)[0]     # measure()'s centroid (the DTM window must hold it)
        if home_cell(o) != (i, j):
            continue
        x0, y0, x1, y1 = poly.bounds
        if not all(map(math.isfinite, (x0, y0, x1, y1, c[0], c[1]))):   # a broken footprint (measure() cannot cover it either)
            continue
        if not inside(poly, ((x0 + x1) / 2, (y0 + y1) / 2)):   # the box centre (frame_of's centroid lay metres outside before
            continue                                            # its 2026-12-18 fix)
        out.append(((key_of(o), *poly.bounds, float(c[0]), float(c[1])), o))
    out.sort(key=lambda t: t[0][0])
    return out


def area_filter(a):
    """(cells, inside) for --county / --box / --all."""
    import shapely
    if a.box:
        x0, y0, x1, y1 = (float(v) for v in a.box.split(","))
        inside = lambda poly, c: (lambda b: b[0] >= x0 and b[1] >= y0 and b[2] <= x1 and b[3] <= y1)(poly.bounds)
        bounds = (x0, y0, x1, y1)
    elif a.county:
        g = json.load(open(a.counties))
        f = [f for f in g["features"] if f["properties"].get("name") == a.county]
        if not f:
            raise SystemExit(f"no county {a.county} in {a.counties}")
        shape = shapely.geometry.shape(f[0]["geometry"])
        shapely.prepare(shape)
        inside = lambda poly, c: shapely.contains_xy(shape, c[0], c[1])
        bounds = shape.bounds
    else:
        inside = lambda poly, c: True
        bounds = None
    cells = []
    for p in glob.glob(os.path.join(a.data, "osm", "*.gtnd")):
        i, j = (int(v) for v in os.path.basename(p)[:-5].split("_"))
        if bounds is None or (i * bh.CELL < bounds[2] and (i + 1) * bh.CELL > bounds[0] and j * bh.CELL < bounds[3] and (j + 1) * bh.CELL > bounds[1]):
            cells.append((i, j))
    cells.sort()
    random.Random(1217).shuffle(cells)   # a run stopped by the byte cap is a random sample of the area
    return cells, inside


# ---------------------------------------------------------------- download ---------------------------------------------------------

class Net:
    """One or two requests in flight, a pause between them, gzip, back-off; counts bytes, requests, errors, throttles."""

    def __init__(self, inflight, pause, max_bytes, max_throttles=4, log=print):
        self.sem = threading.Semaphore(inflight)
        self.lock = threading.Lock()
        self.pause, self.max_bytes, self.max_throttles, self.log = pause, max_bytes, max_throttles, log
        self.next_at = 0.0
        self.bytes = self.requests = self.errors = self.throttles = self.run_throttles = 0
        self.stop = None

    def _wait(self):
        while True:
            with self.lock:
                if self.stop:
                    raise Stop(self.stop)
                now = time.time()
                if now >= self.next_at:
                    self.next_at = now + self.pause
                    return
                d = self.next_at - now
            time.sleep(min(d, 5))

    def _backoff(self, s):
        with self.lock:
            self.next_at = max(self.next_at, time.time() + s)

    def get(self, url, expect):
        """(GeoTIFF bytes decompressed, (wire bytes, requests, errors) of this call); retries; raises Stop when the service says stop."""
        delays = [5, 20, 60, 180]
        mine = [0, 0, 0]
        for attempt in range(len(delays) + 1):
            if self.bytes >= self.max_bytes:
                with self.lock:
                    self.stop = self.stop or f"byte cap {self.max_bytes / 1e6:.0f} MB reached"
            self._wait()
            with self.sem:
                try:
                    req = urllib.request.Request(url, headers={"User-Agent": UA, "Accept-Encoding": "gzip"})
                    with urllib.request.urlopen(req, timeout=120) as r:
                        body = r.read(expect * 2 + 1_000_000)
                        enc = r.headers.get("Content-Encoding", "")
                    with self.lock:
                        self.requests += 1
                        self.bytes += len(body)
                    mine[0] += len(body)
                    mine[1] += 1
                    if enc == "gzip":
                        body = gzip.GzipFile(fileobj=__import__("io").BytesIO(body)).read(expect + 1_000_000)
                    if body[:4] in (b"II*\x00", b"MM\x00*"):
                        with self.lock:
                            self.run_throttles = 0
                        if len(body) > expect + 1_000_000:
                            raise ValueError("answer larger than the window")
                        return body, tuple(mine)
                    text = body[:2000].decode("latin-1", "replace")
                    if "Overforbruk" in text or "(429)" in text or "(427)" in text:
                        raise Throttled(" ".join(text.split())[-120:])
                    raise ValueError("not a TIFF: " + " ".join(text.split())[:160])
                except Throttled as e:
                    self._throttled(str(e))
                    continue
                except urllib.error.HTTPError as e:
                    with self.lock:
                        self.requests += 1
                    mine[1] += 1
                    if e.code in (429,):
                        self._throttled(f"HTTP {e.code}")
                        continue
                    if e.code == 403:
                        with self.lock:
                            self.stop = "HTTP 403"
                        raise Stop("HTTP 403")
                    err = f"HTTP {e.code}"
                except (urllib.error.URLError, TimeoutError, ConnectionError, OSError, ValueError) as e:
                    err = f"{type(e).__name__}: {e}"
            with self.lock:
                self.errors += 1
            mine[2] += 1
            self.log(f"  error ({err}), attempt {attempt + 1}")
            if attempt < len(delays):
                self._backoff(delays[attempt])
        raise RuntimeError(err)

    def _throttled(self, why):
        with self.lock:
            self.throttles += 1
            self.run_throttles += 1
            n = self.run_throttles
            if n > self.max_throttles:
                self.stop = f"quota answer {n} times in a row: {why}"
        self.log(f"  QUOTA answer #{n}: {why}; backing off {min(1800, 120 * 2 ** (n - 1))} s")
        if self.stop:
            raise Stop(self.stop)
        self._backoff(min(1800, 120 * 2 ** (n - 1)))


def fetch_wcs(net, product, box, path):
    x0, y0, x1, y1 = box
    w, h = x1 - x0, y1 - y0
    body, st = net.get(WCS.format(p=product, x0=x0, y0=y0, x1=x1, y1=y1, w=w, h=h), w * h * 4 + 4096)
    with open(path, "wb") as f:
        f.write(body)
    return st


def fetch_local(src, product, box, path):
    """Validation source: the same window cut from local 1000 m tiles (gdal_translate -projwin; no download)."""
    vrt = os.path.join(os.path.dirname(path), f"local_{product}.vrt")
    if not os.path.exists(vrt):
        tiles = sorted(glob.glob(os.path.join(src, f"*_{product}_*_*.tif")))
        subprocess.run(["gdalbuildvrt", "-q", "-vrtnodata", "-99999", vrt] + tiles, check=True)   # outside: no data, as Mosaic
    x0, y0, x1, y1 = box
    subprocess.run(["gdal_translate", "-q", "-projwin", str(x0), str(y1), str(x1), str(y0), vrt, path], check=True)


# ---------------------------------------------------------------- measuring (pool worker) --------------------------------------------

def read_window(path, box):
    """A bake_building_heights.Mosaic over one window file (its at() and covers() unchanged); checks the georeference."""
    x0, y0, x1, y1 = box
    out = path + ".bin"
    subprocess.run(["gdal_translate", "-q", "-of", "ENVI", "-ot", "Float32", path, out], check=True)
    hdr = open(path + ".hdr").read() if os.path.exists(path + ".hdr") else open(out[:-4] + ".hdr").read()
    w = int(re.search(r"samples\s*=\s*(\d+)", hdr).group(1))
    h = int(re.search(r"lines\s*=\s*(\d+)", hdr).group(1))
    mi = [s.strip() for s in re.search(r"map info\s*=\s*\{([^}]*)\}", hdr).group(1).split(",")]
    ox, oy, px, py = float(mi[3]), float(mi[4]), float(mi[5]), float(mi[6])
    if (w, h) != (x1 - x0, y1 - y0) or (ox, oy) != (x0, y1) or (px, py) != (1.0, 1.0) or float(mi[1]) != 1 or float(mi[2]) != 1:
        raise ValueError(f"window {box}: the file says {w}×{h} at ({ox}, {oy}) px {px}")
    v = np.fromfile(out, "<f4")
    if v.size != w * h:
        raise ValueError(f"window {box}: {v.size} values")
    v = v.reshape(h, w)
    v[(v < -500) | (v > 3000)] = np.nan
    m = bh.Mosaic.__new__(bh.Mosaic)
    m.e0, m.n0, m.e1, m.n1, m.a = x0, y0, x1, y1, v
    return m


def window_files(raw, wid):
    base = os.path.join(raw, wid.replace(":", "_"))
    return base + "_dom.tif", base + "_dtm.tif"


def remove_window(raw, wid):
    for p in window_files(raw, wid):
        for f in (p, p + ".bin", p + ".hdr", p + ".bin.aux.xml", p + ".aux.xml", p[:-4] + ".hdr"):
            if os.path.exists(f):
                os.remove(f)


def measure_window(args):
    """(wid, [(key, m or None)], seconds): every building of one window, measure() unchanged."""
    wid, raw, dom_box, dtm_box, objs = args
    t = time.time()
    dp, tp = window_files(raw, wid)
    dom, dtm = read_window(dp, dom_box), read_window(tp, dtm_box)
    out = []
    for o in objs:
        try:
            m = bh.measure(o, dom, dtm, to_utm())
        except Exception as e:            # one odd footprint ends that building only
            m = {"error": f"{type(e).__name__}: {e}"}
        out.append((key_of(o), m))
    return wid, out, time.time() - t


# ---------------------------------------------------------------- database ---------------------------------------------------------

SCHEMA = """
create table if not exists windows(id text primary key, cell text, x0 int, y0 int, x1 int, y1 int, dx0 int, dy0 int, dx1 int, dy1 int,
  n int, status text, bytes int, requests int, errors int, t_fetch real, t_measure real, at text);
create table if not exists results(key integer primary key, window text, status text, e int, r int, s int, p int, a int, c int,
  eaves real, ridge real, shape int, angle real, pitch real, cover real, npts int, rms real, area real, cx real, cy real, ground real);
create table if not exists cells(id text primary key, buildings int, windows int, at text);
create table if not exists events(at text, what text);
create table if not exists meta(k text primary key, v text);
"""


def db_open(path):
    db = sqlite3.connect(path)
    db.executescript(SCHEMA)
    return db


def now():
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())


# ---------------------------------------------------------------- commands ---------------------------------------------------------

def cmd_plan(a):
    cells, inside = area_filter(a)
    costs = [int(c) for c in str(a.costs or a.cost).split(",")]
    t0 = time.time()
    n = 0
    acc = {c: [0, 0, 0, []] for c in costs}     # windows, DOM px, DTM px, buildings a window
    for k, (i, j) in enumerate(sorted(cells)):
        b = cell_buildings(a.data, i, j, inside)
        if not b:
            continue
        n += len(b)
        for c in costs:
            ws = plan([it for it, _ in b], c, a.max_side)
            acc[c][0] += len(ws)
            acc[c][1] += sum(area(w[0]) for w in ws)
            acc[c][2] += sum(area(w[1]) for w in ws)
            acc[c][3] += [len(w[2]) for w in ws]
        if k % 200 == 0:
            print(f"  {k}/{len(cells)} cells, {n} buildings, {time.time() - t0:.0f} s", flush=True)
    for c in costs:
        nw, dom, dtm, sizes = acc[c]
        s = np.array(sizes or [0])
        print(f"plan cost {c} max_side {a.max_side}: {n} buildings, {nw} windows ({2 * nw} requests), {n / max(nw, 1):.1f} buildings a "
              f"window (median {np.median(s):.0f}, p90 {np.quantile(s, 0.9):.0f}); DOM {dom / 1e6:.1f} Mpx, DTM {dtm / 1e6:.1f} Mpx = "
              f"{(dom + dtm) * 4 / 1e9:.2f} GB as Float32 ({(dom + dtm) * 4 / max(n, 1) / 1e3:.1f} kB a building)")
    print(f"{time.time() - t0:.0f} s")


def cmd_run(a):
    import multiprocessing
    os.makedirs(a.raw, exist_ok=True)
    if os.path.realpath(a.raw).startswith(os.path.realpath(os.path.dirname(os.path.abspath(__file__)))):
        raise SystemExit("--raw must not be the scripts' folder")
    db = db_open(a.db)
    logf = open(a.db + ".log", "a")

    def log(s):
        line = f"{now()} {s}"
        print(line, flush=True)
        logf.write(line + "\n")
        logf.flush()
    pool = multiprocessing.get_context("fork").Pool(a.jobs)
    cells, inside = area_filter(a)
    params = json.dumps({"cost": a.cost, "max_side": a.max_side, "margin": MARGIN, "dtm_margin": DTM_MARGIN})
    had = db.execute("select v from meta where k = 'plan'").fetchone()
    if had and had[0] != params:     # window ids are plan indices: a resumed cell must be planned the same way
        raise SystemExit(f"{a.db} was planned with {had[0]}, not {params}")
    db.execute("insert or replace into meta values ('plan', ?)", (params,))
    done_bytes = db.execute("select coalesce(sum(bytes), 0) from windows").fetchone()[0]
    net = Net(a.inflight, a.pause, a.max_mb * 1e6 - done_bytes, log=log)
    local = a.source.startswith("local:")
    log(f"run: {len(cells)} cells, source {a.source}, {done_bytes / 1e6:.1f} MB already, cap {a.max_mb} MB, inflight {a.inflight}")
    db.execute("insert into events values (?, ?)", (now(), f"start {a.source} cells {len(cells)}"))
    db.commit()
    fx = ThreadPoolExecutor(a.inflight)
    t_run = time.time()
    stopped = None
    for ci, (i, j) in enumerate(cells):
        cid = f"{i}_{j}"
        if db.execute("select 1 from cells where id = ?", (cid,)).fetchone():
            continue
        b = cell_buildings(a.data, i, j, inside)
        ws = plan([it for it, _ in b], a.cost, a.max_side)
        objs = {it[0]: o for it, o in b}
        done = {r[0] for r in db.execute("select id from windows where cell = ? and status = 'done'", (cid,))}
        todo = [(f"{cid}:{k}", w) for k, w in enumerate(ws) if f"{cid}:{k}" not in done]
        log(f"cell {cid} ({ci + 1}/{len(cells)}): {len(b)} buildings, {len(ws)} windows, {len(todo)} to do")
        results, lock, busy = [], threading.Lock(), [0]

        def fetch(wid, w):
            dp, tp = window_files(a.raw, wid)
            t, st = time.time(), (0, 0, 0)
            try:
                if local:
                    fetch_local(a.source[6:], "dom", w[0], dp)
                    fetch_local(a.source[6:], "dtm", w[1], tp)
                else:
                    s1 = fetch_wcs(net, "dom", w[0], dp)
                    s2 = fetch_wcs(net, "dtm", w[1], tp)
                    st = tuple(x + y for x, y in zip(s1, s2))
            except Exception as e:
                with lock:
                    results.append((wid, w, (*st, time.time() - t), None, e))
                return
            stats = (*st, time.time() - t)
            pool.apply_async(measure_window, ((wid, a.raw, w[0], w[1], [objs[it[0]] for it in w[2]]),),
                             callback=lambda res, wid=wid, w=w, stats=stats: add(wid, w, stats, res, None),
                             error_callback=lambda e, wid=wid, w=w, stats=stats: add(wid, w, stats, None, e))

        def add(*r):
            with lock:
                results.append(r)

        def drain():
            nonlocal stopped
            with lock:
                batch = results[:]
                results.clear()
            for wid, w, (nb, nr, ne, tf), res, err in batch:
                remove_window(a.raw, wid)
                busy[0] -= 1
                if isinstance(err, Stop):
                    stopped = str(err)
                    continue
                if err is not None:
                    log(f"  window {wid}: failed: {type(err).__name__}: {err}")
                    db.execute("insert or replace into windows values (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                               (wid, cid, *w[0], *w[1], len(w[2]), "error", nb, nr, ne, tf, 0, now()))
                    continue
                _, rows, tm = res
                for key, m in rows:
                    if m is None or "error" in m:
                        db.execute("insert or replace into results(key, window, status) values (?,?,?)",
                                   (key, wid, "skip" if m is None else "error"))
                        continue
                    e = bh.encode(m)
                    db.execute("insert or replace into results values (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                               (key, wid, "ok", e["e"], e["r"], e["s"], e["p"], e["a"], e["c"], m["eaves"], m["ridge"],
                                int(m["shape"]), m["angle"], m["pitch"], m["cover"], m["n"], m["rms"], m["area"], m["cx"],
                                m["cy"], m["ground"]))
                db.execute("insert or replace into windows values (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                           (wid, cid, *w[0], *w[1], len(w[2]), "done", nb, nr, ne, tf, tm, now()))
            if batch:
                db.commit()

        for wid, w in todo:
            if net.stop or stopped:
                break
            while busy[0] >= a.queue:      # at most --queue windows fetched or being measured (files on disk)
                drain()
                time.sleep(0.05)
            busy[0] += 1
            fx.submit(fetch, wid, w)
            drain()
        while busy[0] > 0:
            drain()
            time.sleep(0.1)
        ndone = db.execute("select count(*) from windows where cell = ? and status = 'done'", (cid,)).fetchone()[0]
        if not (net.stop or stopped) and ndone == len(ws):
            db.execute("insert or replace into cells values (?,?,?,?)", (cid, len(b), len(ws), now()))
            db.commit()
        el = time.time() - t_run
        log(f"  cell {cid} end: {net.bytes / 1e6:.1f} MB, {net.requests} requests, {net.errors} errors, {net.throttles} quota answers "
            f"this run, {el:.0f} s")
        if net.stop or stopped:
            stopped = stopped or net.stop
            break
    fx.shutdown(wait=True)
    pool.close()
    pool.join()
    db.execute("insert into events values (?, ?)", (now(), f"end {stopped or 'complete'} bytes {net.bytes} requests {net.requests} "
                                                     f"errors {net.errors} throttles {net.throttles} seconds {time.time() - t_run:.0f}"))
    db.commit()
    log(f"run end: {stopped or 'complete'}; {net.bytes / 1e6:.1f} MB, {net.requests} requests, {net.errors} errors, "
        f"{net.throttles} quota answers, {time.time() - t_run:.0f} s")
    leftover = glob.glob(os.path.join(a.raw, "*"))
    if leftover:
        log(f"  {len(leftover)} files left in {a.raw} (local VRTs or an interrupted window)")


def cmd_stats(a):
    db = db_open(a.db)
    q = lambda s: db.execute(s).fetchone()
    nw, nb, req, err, tf, tm, nbld = q("select count(*), sum(bytes), sum(requests), sum(errors), sum(t_fetch), sum(t_measure), sum(n) "
                                       "from windows where status = 'done'")
    print(f"windows done {nw}, buildings in them {nbld}; {(nb or 0) / 1e6:.1f} MB, {req} requests, {err} errors; fetch {tf or 0:.0f} s, "
          f"measure {tm or 0:.0f} s (summed)")
    for st, n in db.execute("select status, count(*) from results group by status"):
        print(f"  results {st}: {n}")
    for c, n in db.execute("select c, count(*) from results where status = 'ok' group by c"):
        print(f"  conf {c}: {n}")
    for s, n in db.execute("select s, count(*) from results where status = 'ok' and c = 2 group by s"):
        print(f"  conf 2 shape {bh.SHAPES[s]}: {n}")
    if nbld:
        print(f"per 1000 buildings: {(nb or 0) / nbld * 1000 / 1e6:.2f} MB, {req / nbld * 1000:.0f} requests")
    t0, t1 = q("select min(at), max(at) from windows where status = 'done'")
    print(f"first / last window {t0} / {t1}")
    for at, what in db.execute("select * from events"):
        print(f"  {at} {what}")


def cmd_export(a):
    db = db_open(a.db)
    cols = [r[1] for r in db.execute("pragma table_info(results)")]
    with open(a.csv, "w") as f:
        f.write(",".join(cols) + "\n")
        for r in db.execute("select * from results order by key"):
            f.write(",".join("" if v is None else (f"{v:.3f}" if isinstance(v, float) else str(v)) for v in r) + "\n")
    print(f"wrote {a.csv}")


def cmd_write(a):
    """Layer osmh into the osm cells holding measured buildings: a test bundle at --out (never inside --data)."""
    if os.path.realpath(a.out).startswith(os.path.realpath(a.data)):
        raise SystemExit("--out must not be inside --data")
    db = db_open(a.db)
    res = {k: {"e": e, "r": r, "s": s, "p": p, "a": an, "c": c}
           for k, e, r, s, p, an, c in db.execute("select key, e, r, s, p, a, c from results where status = 'ok' and c > 0")}
    xs = [(cx, cy) for cx, cy in db.execute("select cx, cy from results where status = 'ok'")]
    cells = {(int(x // bh.CELL), int(y // bh.CELL)) for x, y in xs}
    cells |= {(i + di, j + dj) for i, j in cells for di in (-1, 0, 1) for dj in (-1, 0, 1)}   # a footprint over a cell edge
    same_fs = os.path.exists(a.out) and os.stat(a.data).st_dev == os.stat(a.out).st_dev
    if same_fs:
        bh.link_bundle(a.data, a.out)          # the whole test bundle (hard links; touched files written as real files)
    else:                                      # another disk: a delta (touched osm cells, dict, manifest) to lay over a bundle copy
        if os.path.exists(a.out) and os.listdir(a.out):
            raise SystemExit(f"{a.out} is not empty: move it aside first")
        os.makedirs(os.path.join(a.out, "osm"), exist_ok=True)
        os.makedirs(os.path.join(a.out, "dict"), exist_ok=True)
        __import__("shutil").copy2(os.path.join(a.data, "manifest.json"), os.path.join(a.out, "manifest.json"))
    gd = {"osmb": json.load(open(os.path.join(a.data, "dict", "osmb.json")))}
    total = 0
    for i, j in sorted(cells):
        src = os.path.join(a.data, "osm", f"{i}_{j}.gtnd")
        if not os.path.exists(src):
            continue
        layers = gtnd.read_cell(open(src, "rb").read())
        if "osmb" not in layers:
            continue
        h, objs = gtnd.decode_layer(layers["osmb"], gd)
        keys = sorted({key_of(o) for o in objs if "building" in o.attrs} & res.keys())
        if not keys:
            continue
        rows = [gtnd.Obj(k, gtnd.POINT, [], res[k]) for k in keys]
        raw = gtnd.encode_layer(rows, "4326", h["q"], 0, h["origin"], {"layer": "osmh"}, bh.DICT, "osmh")
        dst = os.path.join(a.out, "osm", f"{i}_{j}.gtnd")
        after = bh.write_cell_safely(dst, [(n, layers[n]) for n in layers if n != "osmh"] + [("osmh", raw)])
        total += len(rows)
        print(f"cell {i}_{j}: {len(rows)} measured, {os.path.getsize(src)} → {after} bytes", flush=True)
    json.dump(bh.DICT, open(os.path.join(a.out, "dict", "osmh.json"), "w"), separators=(",", ":"))
    mp = os.path.join(a.out, "manifest.json")
    man = json.load(open(mp))
    if "osmh" not in man["groups"]["osm"]["layers"]:
        man["groups"]["osm"]["layers"].append("osmh")
    man["stamps"]["osm"] = man["stamps"]["osm"][:8] + "dom2"
    man["stamps"]["dict"] = man["stamps"]["dict"][:8] + "dom2"
    man["sources"]["dom"] = "Kartverket DOM/DTM 1 m (hoydedata.no WCS, CC BY 4.0), streamed, " + now()
    if os.path.exists(mp) and os.stat(mp).st_nlink > 1:
        os.unlink(mp)
    json.dump(man, open(mp + ".tmp", "w"), separators=(",", ":"))
    os.replace(mp + ".tmp", mp)
    print(f"osmh rows {total} ({'full test bundle' if same_fs else 'delta: osm cells, dict/osmh.json, manifest.json'})")


# ---------------------------------------------------------------- self-test --------------------------------------------------------

def selftest():
    rng = random.Random(3)
    # A town block (40 houses on 200 × 200 m) and scattered farms (8 over 6 km): every footprint inside its window.
    items = []
    for k in range(40):
        x, y = 1000 + rng.uniform(0, 200), 1000 + rng.uniform(0, 200)
        items.append((k, x - 6, y - 4, x + 6, y + 4, x, y))
    for k in range(8):
        x, y = rng.uniform(0, 6000), rng.uniform(3000, 9000)
        items.append((100 + k, x - 10, y - 8, x + 10, y + 8, x, y))
    ws = plan(items, cost=10000, max_side=256)
    seen = sorted(i[0] for w in ws for i in w[2])
    assert seen == sorted(i[0] for i in items), "every building in exactly one window"
    for dom, dtm, its in ws:
        for it in its:
            assert dom[0] <= it[1] - 1 and dom[1] <= it[2] - 1 and dom[2] >= it[3] + 1 and dom[3] >= it[4] + 1, (dom, it)
            assert dtm[0] <= it[5] - 1 and dtm[1] <= it[6] - 1 and dtm[2] >= it[5] + 1 and dtm[3] >= it[6] + 1, (dtm, it)
        assert len(its) == 1 or max(dom[2] - dom[0], dom[3] - dom[1]) <= 256
    farms = [w for w in ws if w[2][0][0] >= 100]
    assert len(farms) == 8, "farms kilometres apart: one window each"
    town = [w for w in ws if w[2][0][0] < 100]
    assert len(town) <= 4, f"a dense block: few windows ({len(town)})"
    assert ws == plan(list(reversed(items)), cost=10000, max_side=256), "deterministic"
    assert len(plan(items, cost=10 ** 9, max_side=256)) < len(plan(items, cost=100, max_side=256))
    # Quota answer → Throttled; then a TIFF.
    class FakeNet(Net):
        def __init__(s, answers):
            super().__init__(1, 0, 1e12, max_throttles=1, log=lambda s: None)
            s.answers = answers
            s._backoff = lambda sec: None
    body_q = b'<?xml version="1.0"?><ServiceExceptionReport><ServiceException>[99][Interceptor] Overforbruk over lang tid. (429)</ServiceException></ServiceExceptionReport>'
    tiff = b"II*\x00" + b"\0" * 100
    import io
    real = urllib.request.urlopen
    class R(io.BytesIO):
        headers = {}
        def __enter__(s): return s
        def __exit__(s, *x): pass
    try:
        n = FakeNet([body_q, tiff])
        urllib.request.urlopen = lambda req, timeout: R(n.answers.pop(0))
        assert n.get("http://x", 1000)[0] == tiff and n.throttles == 1 and n.run_throttles == 0
        n = FakeNet([body_q, body_q, body_q])
        urllib.request.urlopen = lambda req, timeout: R(n.answers.pop(0))
        try:
            n.get("http://x", 1000)
            raise AssertionError("two quota answers in a row must stop (max_throttles 1)")
        except Stop:
            pass
    finally:
        urllib.request.urlopen = real
    print("bake_building_heights_stream self-test ok")


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[1])
    ap.add_argument("cmd", nargs="?", choices=["plan", "run", "stats", "export", "write"])
    ap.add_argument("--data", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--county")
    ap.add_argument("--counties", default=COUNTIES, help="GeoJSON of the counties in EPSG:25833 (OSM admin_level 4)")
    ap.add_argument("--box", help="e0,n0,e1,n1: buildings whose footprint lies inside")
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--cost", type=int, default=10000, help="pixels one request is worth when merging windows")
    ap.add_argument("--costs", help="plan: several costs in one pass, e.g. 2000,10000,40000")
    ap.add_argument("--max-side", type=int, default=256)
    ap.add_argument("--db", default="/media/pc/SSD2/dom-stream/out/heights.sqlite")
    ap.add_argument("--raw", default="/media/pc/SSD2/dom-stream/raw")
    ap.add_argument("--source", default="wcs", help="wcs | local:<dir of tiles> (validation, no download)")
    ap.add_argument("--max-mb", type=float, default=2000)
    ap.add_argument("--inflight", type=int, default=1, choices=[1, 2])
    ap.add_argument("--pause", type=float, default=0.5, help="s between requests")
    ap.add_argument("--jobs", type=int, default=4)
    ap.add_argument("--queue", type=int, default=6, help="windows on disk at most")
    ap.add_argument("--csv")
    ap.add_argument("--out")
    ap.add_argument("--selftest", action="store_true")
    ap.add_argument("--margin", type=int, default=2, help="m around the footprint boxes (0 gives the same results)")
    a = ap.parse_args()
    global MARGIN
    MARGIN = a.margin
    if a.selftest:
        return selftest()
    if not a.cmd:
        ap.error("a command or --selftest")
    if a.cmd in ("plan", "run") and not (a.county or a.box or a.all):
        ap.error("--county, --box or --all")
    {"plan": cmd_plan, "run": cmd_run, "stats": cmd_stats, "export": cmd_export, "write": cmd_write}[a.cmd](a)


if __name__ == "__main__":
    main()
