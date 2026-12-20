#!/usr/bin/env python3
"""Local web server for the Unity build that also keeps the game's log as text files.

    python3 unity/Tools/serve.py [DIR] [--port 8000]

Serves DIR (default unity/Build/Web) like `python3 -m http.server`, on 127.0.0.1 only. A page opened from localhost
sends its start-up and game log here (POST /__rally/log, WebGL template index.html); each page load is written to
unity/Logs/web/<date>-<time>-<id>.log and copied to unity/Logs/web/latest.log, so the log of a test run can be read
afterwards (owner 2026-12-20: "When running tests on development machine create text file logs which claude can read").
"""
import argparse
import http.server
import json
import os
import re
import shutil
import time

HERE = os.path.dirname(os.path.abspath(__file__))
LOGS = os.path.join(HERE, "..", "Logs", "web")
files = {}   # page id -> log path


class Handler(http.server.SimpleHTTPRequestHandler):
    def do_POST(self):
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
    a = ap.parse_args()
    os.chdir(a.dir)
    print(f"serving {os.path.abspath(a.dir)} at http://localhost:{a.port}/ · logs in {os.path.abspath(LOGS)}")
    http.server.ThreadingHTTPServer(("127.0.0.1", a.port), Handler).serve_forever()


if __name__ == "__main__":
    main()
