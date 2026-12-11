#!/usr/bin/env python3
"""Runs a web build (make game PLATFORM=web) in headless Firefox and fetches its results.

    tests/web_run.py <build dir> <output.txt> [--screenshot out.png] [--timeout s] [--profile dir] [--port n] NAME=value...

Serves the directory, opens index.html with the NAME=value pairs as its query string (the
runtime's environment, see runtime/platform/sdl2/web_pre.js) and waits until the page has
posted what the program printed and, with MGRT_FRAMES and --screenshot, the last frame.
--profile: a Firefox profile that is kept (saves live in its IndexedDB, per host and port:
give --port too); else a fresh one.
"""
import http.server
import os
import shutil
import subprocess
import sys
import tempfile
import threading
import urllib.parse


def main():
    args = sys.argv[1:]
    directory, output = args[0], args[1]
    screenshot, timeout, env, keep, port = None, 120, {}, None, 0
    i = 2
    while i < len(args):
        if args[i] == '--screenshot':
            screenshot = args[i + 1]
            i += 2
        elif args[i] == '--profile':
            keep = args[i + 1]
            i += 2
        elif args[i] == '--port':
            port = int(args[i + 1])
            i += 2
        elif args[i] == '--timeout':
            timeout = int(args[i + 1])
            i += 2
        else:
            name, value = args[i].split('=', 1)
            env[name] = value
            i += 1
    done = threading.Event()
    got = {}

    class Handler(http.server.SimpleHTTPRequestHandler):
        def __init__(self, *a, **k):
            super().__init__(*a, directory=directory, **k)

        def log_message(self, *a):
            if os.environ.get('WEB_RUN_LOG'):
                sys.stderr.write('web_run: ' + a[0] % a[1:] + '\n')

        def do_POST(self):
            body = self.rfile.read(int(self.headers.get('Content-Length', 0)))
            got[self.path.rsplit('/', 1)[-1]] = body
            self.send_response(204)
            self.end_headers()
            if self.path.endswith('/done'):
                done.set()

    server = http.server.ThreadingHTTPServer(('127.0.0.1', port), Handler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    base = 'http://127.0.0.1:%d' % server.server_address[1]
    env['MGRT_UPLOAD'] = base + '/result'
    if screenshot:
        env['MGRT_SCREENSHOT'] = '/screenshot.png'
    # next to the build: a Firefox from a snap package cannot use /tmp
    if keep:
        os.makedirs(keep, exist_ok=True)
    profile = keep or tempfile.mkdtemp(prefix='firefox-profile-', dir=os.path.dirname(os.path.abspath(directory)))
    browser = subprocess.Popen([os.environ.get('FIREFOX', 'firefox'), '--headless', '--no-remote', '--profile', profile,
                                base + '/index.html?' + urllib.parse.urlencode(env)],
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    ok = done.wait(timeout)
    browser.terminate()
    try:
        browser.wait(10)
    except subprocess.TimeoutExpired:
        browser.kill()
    server.shutdown()
    if not keep:
        shutil.rmtree(profile, ignore_errors=True)
    with open(output, 'wb') as f:
        f.write(got.get('output', b''))
    if screenshot and 'screenshot' in got:
        with open(screenshot, 'wb') as f:
            f.write(got['screenshot'])
    if not ok:
        sys.exit('web_run: no result after %d s' % timeout)
    if screenshot and 'screenshot' not in got:
        sys.exit('web_run: no screenshot')


if __name__ == '__main__':
    main()
