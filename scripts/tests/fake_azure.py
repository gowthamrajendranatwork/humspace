#!/usr/bin/env python3
"""Stands in for `az` and `curl`, keeping a small copy of Azure's state in a file. Used only by tests."""

import fcntl
import json
import os
import sys
from pathlib import Path
from typing import Any

import jmespath

STATE = Path(os.environ["FAKE_STATE"])
lock = STATE.with_suffix(".lock").open("w")
fcntl.flock(lock, fcntl.LOCK_EX)
state: dict[str, Any] = json.loads(STATE.read_text())
args = sys.argv[1:]
state["log"].append(" ".join([Path(sys.argv[0]).name, *args]))


def option(*names: str) -> str:
    return next((args[args.index(n) + 1] for n in names if n in args), "")


def finish(result: object = None, code: int = 0) -> None:
    new = STATE.with_suffix(".new")
    new.write_text(json.dumps(state))
    new.replace(STATE)
    if result is not None and option("-o") != "none":
        query = option("--query")
        value = jmespath.search(query, result) if query else result
        if isinstance(value, list):
            print("\n".join(str(v) for v in value))
        elif value is not None:
            print(value if isinstance(value, str) else json.dumps(value))
    sys.exit(code)


def revision(app: str, name: str) -> dict[str, Any]:
    version = name.split("--")[1]
    healthy = version not in state["unhealthy"]
    return {"name": name, "properties": {"healthState": "Healthy" if healthy else "Unhealthy", "fqdn": f"{name}.test"}}


def show(app: str) -> dict[str, Any]:
    a = state["apps"][app]
    traffic = [{"revisionName": r, "weight": w} for r, w in a["traffic"].items()]
    ingress = {"traffic": traffic, "fqdn": f"{app}.test", "customDomains": a.get("domains")}
    return {"name": app, "id": f"/id/{app}", "tags": a["tags"], "properties": {"configuration": {"ingress": ingress}}}


if Path(sys.argv[0]).name == "curl":
    host, path = args[-1].removeprefix("https://").split("/", 1)
    if "--" not in host:
        traffic = state["apps"][host.removesuffix(".test")]["traffic"]
        host = max(traffic, key=traffic.get)
    version = host.removesuffix(".test").split("--")[1]
    if version in state["dead"] or (version in state["dies_in_canary"] and state["apps"]["ca-api"]["traffic"].get(f"ca-api--{version}")):
        finish(code=22)
    print(json.dumps({"version": version}, separators=(",", ":")) if path == "version" else "Healthy")
    finish()

name = option("-n")
match [a for a in args[: next((i for i, a in enumerate(args) if a.startswith("-")), len(args))]]:
    case ["containerapp", "list"]:
        finish([show(a) for a in state["apps"]])
    case ["containerapp", "show"]:
        finish(show(name))
    case ["containerapp", "job", "start"]:
        finish({"name": "run-1"})
    case ["containerapp", "job", "execution", "show"]:
        finish({"properties": {"status": state["migration"]}})
    case ["containerapp", "ingress", "traffic", "set"]:
        weights = dict(a.split("=") for a in args[args.index("--revision-weight") + 1 :] if "=" in a)
        state["apps"][name]["traffic"] = {r: int(w) for r, w in weights.items()}
        finish()
    case ["containerapp", "revision", "show"]:
        finish(revision(name, option("--revision")))
    case ["containerapp", "revision", "list"]:
        finish([revision(name, r) for r in state["apps"][name]["revisions"]])
    case ["containerapp", "revision", "activate" | "deactivate" as verb]:
        state["apps"][name]["revisions"][option("--revision")] = verb == "activate"
        finish()
    case ["deployment", "group", "create"]:
        p = dict(a.split("=", 1) for a in args[args.index("-p") + 1 :])
        if option("-f") == "infra/apps.bicep":
            for app, stable in (("ca-api", p["apiStableRevision"]), ("ca-analysis", p["analysisStableRevision"])):
                new = f"{app}--{p['version']}"
                a = state["apps"].setdefault(app, {"traffic": {}, "revisions": {}, "tags": {}})
                a["revisions"][new] = True
                a["domains"] = json.loads(p["customDomains"]) if app == "ca-api" else None  # Replaced, as Azure does.
                a["traffic"] = {new: 100} if stable in ("", new) else {stable: 100, new: 0}
        finish()
    case ["monitor", "metrics", "list"]:
        key = "errors" if "5xx" in option("--filter") else "requests"
        data = [{"total": state[key]}, {"total": None}] if state[key] else []
        finish({"value": [{"timeseries": [{"data": data}] if data else []}]})
    case ["tag", "update"]:
        state["apps"]["ca-api"]["tags"] |= dict(a.split("=") for a in args[args.index("--tags") + 1 :] if "=" in a)
        finish()
    case other:
        sys.exit(f"fake az does not know: {other}")
