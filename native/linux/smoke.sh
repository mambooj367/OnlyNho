#!/usr/bin/env bash
# Keep synthetic input inside a fresh virtual X server, with no clipboard manager.
set -euo pipefail
app=$(realpath "${1:?path to the standalone Linux executable}")
xvfb-run -a -s "-screen 0 1600x1000x24 -extension GLX" python3 - "$app" <<'PY'
import ctypes as c
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time

x = c.CDLL("libX11.so.6")
test = c.CDLL("libXtst.so.6")
x.XOpenDisplay.restype = c.c_void_p

def wait_for(read):
    start = time.monotonic()
    while time.monotonic() - start < 15:
        if app.poll() is not None:
            raise RuntimeError(f"Early exit {app.returncode}")
        result = read()
        if result:
            return result
        time.sleep(.1)
    raise TimeoutError(read)

def window():
    tree = subprocess.check_output(["xwininfo", "-root", "-tree"], text=True)
    return re.search(r'(0x[0-9a-f]+) "OnlyNho":.*? 1320x850\S+\s+([+-]\d+)([+-]\d+)', tree)

def key(name, down):
    code = x.XKeysymToKeycode(display, x.XStringToKeysym(name.encode()))
    test.XTestFakeKeyEvent(display, code, int(down), 0)
    x.XFlush(display)
    time.sleep(.04)

def move(a, b):
    test.XTestFakeMotionEvent(display, -1, left + a, top + b, 0)
    x.XFlush(display)
    time.sleep(.04)

def button(number, down):
    test.XTestFakeButtonEvent(display, number, int(down), 0)
    x.XFlush(display)
    time.sleep(.04)

with tempfile.TemporaryDirectory() as home:
    env = {k: v for k, v in os.environ.items()
           if not k.startswith(("XDG_", "DOTNET_", "AVALONIA_", "DBUS_", "WAYLAND_"))}
    env.update(HOME=home, XDG_DATA_HOME=home + "/data", LANG="C.UTF-8")
    path = Path(home) / "data/OnlyNho/Preview2/workspace.json"
    def saved():
        return json.loads(path.read_bytes()) if path.exists() else {}

    app = subprocess.Popen([sys.argv[1]], env=env)
    display = None
    try:
        wait_for(window)
        # Give the X11 backend time to apply the centered startup position.
        time.sleep(.75)
        w = wait_for(window)
        display = c.c_void_p(x.XOpenDisplay(None))
        if not display:
            raise RuntimeError("Xvfb unavailable")
        left, top = int(w[2]), int(w[3])
        x.XSetInputFocus(display, int(w[1], 16), 1, 0)
        move(210, 200)
        button(1, True)
        for i in range(1, 11):
            move(210 + i * 30, 200 + i * 10)
        button(1, False)
        wait_for(lambda: len(saved().get("board", {}).get("items", [])) == 1)
        for name in ("a", "c", "v"):
            key("Control_L", True)
            key(name, True)
            key(name, False)
            key("Control_L", False)
            time.sleep(.25)
        wait_for(lambda: len(saved()["board"]["items"]) == 2)
        move(660, 32)
        button(1, True)
        button(1, False)
        time.sleep(.5)
        move(300, 350)
        key("Shift_L", True)
        button(4, True)
        button(4, False)
        key("Shift_L", False)
        wait_for(lambda: saved()["tab"] == 1 and saved()["graph"]["mode"] == 4)
        print("PASS Linux X11, no GLX, draft, copy/paste, graph pointer")
    finally:
        if app.poll() is None:
            app.terminate()
        app.wait(timeout=10)
        if display:
            x.XCloseDisplay(display)
PY
