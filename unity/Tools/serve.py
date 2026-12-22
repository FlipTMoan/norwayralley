#!/usr/bin/env python3
"""Local web server for the Unity build that also keeps the game's log as text files.

    python3 unity/Tools/serve.py [DIR] [--port 8000]

Serves DIR (default unity/Build/Web) like `python3 -m http.server`, on 127.0.0.1 only. A page opened from localhost
sends its start-up and game log here (POST /__rally/log, WebGL template index.html); each page load is written to
unity/Logs/web/<date>-<time>-<id>.log and copied to unity/Logs/web/latest.log, so the log of a test run can be read
afterwards (owner 2026-12-20: "When running tests on development machine create text file logs which claude can read").

It is also a mirror of the map services (owner 2026-12-22: "keep a kartverket data set locally use that for most development
avoiding loading from source"): the page sends its requests to Kartverket, NIBIO, NVDB, Overpass and OSRM to /__mirror/<host>/...,
and each good answer is kept in --mirror (default ~/rally-bake/raw/mirror) and served from there for ever after. --offline never
asks a service (504 for what is not kept yet); delete a file, or a host's folder, to fetch it again.
"""
import argparse
import hashlib
import http.server
import json
import os
import re
import shutil
import time
import urllib.error
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
LOGS = os.path.join(HERE, "..", "Logs", "web")
files = {}   # page id -> log path
MIRROR = os.path.expanduser("~/rally-bake/raw/mirror")
OFFLINE = False
HOSTS = {"wcs.geonorge.no", "wms.nibio.no", "nvdbapiles.atlas.vegvesen.no", "ogckart-sn1.atlas.vegvesen.no",
         "routing.openstreetmap.de", "router.project-osrm.org", "overpass-api.de", "overpass.private.coffee", "overpass.openstreetmap.fr"}
OVERPASS = {"overpass-api.de", "overpass.private.coffee", "overpass.openstreetmap.fr"}   # one database: an answer counts for all


def good(host, ctype, data):
    """An answer worth keeping: not empty, and not a service's error text sent as a success."""
    if not data:
        return False
    if host == "wcs.geonorge.no":
        return data[:4] in (b"II*\0", b"MM\0*")
    if host in OVERPASS:
        return b'"remark"' not in data[-2000:] and data.lstrip()[:1] == b"{"
    return "xml" not in ctype


class Handler(http.server.SimpleHTTPRequestHandler):
    def do_GET(self):
        if self.path.startswith("/__mirror/"):
            self.mirror(None)
        else:
            super().do_GET()

    def answer(self, status, ctype="text/plain", data=b""):
        self.send_response(status)
        if status != 204:
            self.send_header("Content-Type", ctype)
            self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        if status != 204:
            self.wfile.write(data)

    def mirror(self, body):
        rest = self.path[len("/__mirror/"):]
        if not rest:
            self.answer(204)
            return
        host, _, path = rest.partition("/")
        if host not in HOSTS:
            self.answer(403)
            return
        folder = "overpass" if host in OVERPASS else host
        what = (b"" if folder == "overpass" else path.encode()) + b"\n" + (body or b"")
        name = os.path.join(MIRROR, folder, hashlib.sha256(what).hexdigest()[:32])
        if os.path.exists(name) and os.path.exists(name + ".json"):
            with open(name + ".json", encoding="utf-8") as f:
                meta = json.load(f)
            with open(name, "rb") as f:
                self.answer(200, meta["type"], f.read())
            return
        if OFFLINE:
            self.answer(504, data=b"not in the local mirror (--offline)")
            return
        headers = {k: self.headers[k] for k in ("Accept", "X-Client", "Content-Type") if self.headers.get(k)}
        headers["User-Agent"] = "map-mirror/1.0"
        try:
            with urllib.request.urlopen(urllib.request.Request("https://" + rest, data=body, headers=headers), timeout=90) as r:
                data, ctype = r.read(), r.headers.get("Content-Type", "application/octet-stream")
        except urllib.error.HTTPError as e:
            self.answer(e.code, data=e.read()[:2000])
            return
        except Exception as e:
            self.answer(502, data=str(e)[:200].encode())
            return
        if good(folder if folder != "overpass" else host, ctype, data):
            os.makedirs(os.path.dirname(name), exist_ok=True)
            tmp = f"{name}.{os.getpid()}.{time.monotonic_ns()}"
            with open(tmp, "wb") as f:
                f.write(data)
            os.replace(tmp, name)
            with open(tmp, "w", encoding="utf-8") as f:
                json.dump({"url": "https://" + rest, "body": (body or b"").decode("utf-8", "replace"), "type": ctype,
                           "bytes": len(data), "at": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())}, f)
            os.replace(tmp, name + ".json")
        self.answer(200, ctype, data)

    def do_POST(self):
        if self.path.startswith("/__mirror/"):
            self.mirror(self.rfile.read(int(self.headers.get("Content-Length", 0))))
            return
        if self.path != "/__rally/log":
            self.send_error(404)
            return
        try:
            body = json.loads(self.rfile.read(int(self.headers.get("Content-Length", 0))) or b"{}")
            page = re.sub(r"[^A-Za-z0-9]", "", str(body.get("id", "")))[:16] or "page"
            path = files.get(page)
            if path is None:
                os.makedirs(LOGS, exist_ok=True)
                path = files[page] = os.path.join(LOGS, time.strftime("%Y%m%d-%H%M%S-") + page + ".log")
                with open(path, "a", encoding="utf-8") as f:
                    f.write(f"# Grand Tour Norway log · page {page} · {body.get('url', '')}\n")
            with open(path, "a", encoding="utf-8") as f:
                for line in body.get("lines", []):
                    f.write(str(line).rstrip("\n") + "\n")
            shutil.copyfile(path, os.path.join(LOGS, "latest.log"))
            self.send_response(204)
            self.end_headers()
        except Exception as e:   # a bad post must not stop the server
            self.send_error(400, str(e)[:100])

    def log_message(self, fmt, *args):   # the requests themselves are not logged (the game's log is)
        pass


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("dir", nargs="?", default=os.path.join(HERE, "..", "Build", "Web"))
    ap.add_argument("--port", type=int, default=8000)
    ap.add_argument("--mirror", default=MIRROR, help="where the map services' answers are kept")
    ap.add_argument("--offline", action="store_true", help="never ask a map service, only what is kept")
    a = ap.parse_args()
    globals().update(MIRROR=os.path.abspath(os.path.expanduser(a.mirror)), OFFLINE=a.offline)
    os.chdir(a.dir)
    print(f"serving {os.path.abspath(a.dir)} at http://localhost:{a.port}/ · logs in {os.path.abspath(LOGS)}")
    http.server.ThreadingHTTPServer(("127.0.0.1", a.port), Handler).serve_forever()


if __name__ == "__main__":
    main()
