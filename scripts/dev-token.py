#!/usr/bin/env python3
"""Print a sign-in token for the local API: scripts/dev-token.py alice"""

import base64
import hashlib
import hmac
import json
import os
import sys
import time
from pathlib import Path


def b64(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode()


def signing_key() -> bytes:
    value = os.environ.get("JWT_SIGNING_KEY")
    if not value:
        for line in (Path(__file__).parent.parent / ".env").read_text().splitlines():
            if line.startswith("JWT_SIGNING_KEY="):
                value = line.split("=", 1)[1]
    if not value:
        sys.exit("JWT_SIGNING_KEY is not set. Copy .env.example to .env")
    return base64.b64decode(value)


user = sys.argv[1] if len(sys.argv) > 1 else "me"
now = int(time.time())
claims = {"sub": user, "iss": "local-dev", "aud": "api", "iat": now, "nbf": now, "exp": now + 8 * 3600}
message = ".".join(b64(json.dumps(part).encode()) for part in ({"alg": "HS256", "typ": "JWT"}, claims))
print(message + "." + b64(hmac.new(signing_key(), message.encode(), hashlib.sha256).digest()))
