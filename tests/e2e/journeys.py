#!/usr/bin/env python3
"""End-to-end check of the journeys that matter most. Runs against local containers and against staging.

Needs only Python: BASE_URL=http://localhost:8080 TOKEN=... python3 tests/e2e/journeys.py
Optional: EXPECTED_VERSION fails the run when another version answers.
"""

import json
import os
import sys
import time
import urllib.error
import urllib.request
from typing import Any

BASE_URL = os.environ["BASE_URL"].rstrip("/")
TOKEN = os.environ["TOKEN"]


def call(method: str, path: str, body: object = None, token: str | None = TOKEN) -> tuple[int, Any]:
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    data = None if body is None else json.dumps(body).encode()
    request = urllib.request.Request(BASE_URL + path, data, headers, method=method)
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            text = response.read()
            return response.status, json.loads(text) if text.startswith((b"{", b"[")) else text.decode()
    except urllib.error.HTTPError as error:
        return error.code, None


def expect(label: str, actual: object, wanted: object) -> None:
    ok = actual == wanted
    print(f"{'ok  ' if ok else 'FAIL'} {label}" + ("" if ok else f": got {actual!r}, wanted {wanted!r}"))
    if not ok:
        sys.exit(1)


def wait_until_ready(seconds: int = 90) -> None:
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        try:
            if call("GET", "/health/ready", token=None)[0] == 200:
                return
        except OSError:
            pass
        time.sleep(2)
    sys.exit(f"FAIL {BASE_URL} was not ready after {seconds} seconds")


wait_until_ready()
if version := os.environ.get("EXPECTED_VERSION"):
    expect("the expected version answers", call("GET", "/version", token=None)[1], {"version": version})

expect("the game opens without sign-in", call("GET", "/", token=None)[0], 200)
expect("hosting needs sign-in", call("GET", "/api/rooms", token=None)[0], 401)
expect("a new account may not host yet", call("GET", "/api/account")[1]["canHost"], False)
expect("so it cannot open a room", call("POST", "/api/rooms")[0], 403)
expect("a wrong room code finds nothing", call("GET", "/api/rooms/AAAA", token=None)[0], 404)  # Real codes have no vowels.

expect("notes are closed without sign-in", call("GET", "/api/notes", token=None)[0], 401)

status, note = call("POST", "/api/notes", {"title": "End-to-end", "body": "One fish. Two fish."})
expect("a note can be created", status, 201)
path = f"/api/notes/{note['id']}"
try:
    expect("it can be read back", call("GET", path), (200, note))
    expect(
        "the Python service analyzes it",
        call("GET", f"{path}/analysis"),
        (200, {"words": 4, "sentences": 2, "top_terms": ["fish", "one", "two"]}),
    )
finally:
    status = call("DELETE", path)[0]
expect("it can be deleted", status, 204)
expect("it is gone", call("GET", path)[0], 404)
