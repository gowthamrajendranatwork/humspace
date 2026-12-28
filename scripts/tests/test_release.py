"""Proves that bad releases never keep users, and that rollback works, without needing Azure."""

import json
import os
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from typing import Any

import pytest

SCRIPTS = Path(__file__).parent.parent


class Azure:
    def __init__(self, folder: Path) -> None:
        self.file = folder / "state.json"
        self.bin = folder / "bin"
        self.bin.mkdir()
        for tool in ("az", "curl"):
            (self.bin / tool).write_text(f"#!{sys.executable}\n" + (Path(__file__).parent / "fake_azure.py").read_text())
            (self.bin / tool).chmod(0o755)
        self.save(
            apps={
                app: {"traffic": {f"{app}--v1": 100}, "revisions": {f"{app}--v1": True}, "tags": {}}
                for app in ("ca-api", "ca-analysis")
            },
            migration="Succeeded", unhealthy=[], dead=[], dies_in_canary=[], requests=0, errors=0, log=[],
        )

    @property
    def state(self) -> dict[str, Any]:
        state: dict[str, Any] = json.loads(self.file.read_text())
        return state

    def save(self, **changes: Any) -> None:
        self.file.write_text(json.dumps((self.state if self.file.exists() else {}) | changes))

    def run(self, script: str, **env: str) -> subprocess.CompletedProcess[str]:
        settings = {
            "PATH": f"{self.bin}:{os.environ['PATH']}", "FAKE_STATE": str(self.file), "RESOURCE_GROUP": "rg",
            "POLL_SECONDS": "0.05", "HEALTH_ATTEMPTS": "2", "WATCH_SECONDS": "2",
        }
        return subprocess.run([SCRIPTS / script], env=settings | env, capture_output=True, text=True, timeout=60, check=False)

    def release(self, version: str, **env: str) -> subprocess.CompletedProcess[str]:
        return self.run(
            "release.sh", VERSION=version, PREFIX="app", ENVIRONMENT="staging", REGISTRY_SERVER="r",
            API_IMAGE="r/api@1", ANALYSIS_IMAGE="r/analysis@1", AUTH_CLIENT_ID="id", **env,
        )

    def live(self) -> list[str]:
        """Every version that receives user traffic, for the API and then for the analysis service."""
        apps = self.state["apps"]
        return [r.split("--")[1] for a in ("ca-api", "ca-analysis") for r, w in apps[a]["traffic"].items() if w]


@pytest.fixture
def azure(tmp_path: Path) -> Azure:
    return Azure(tmp_path)


def test_a_good_release_goes_through_a_canary_to_everyone(azure: Azure) -> None:
    azure.save(requests=1000, errors=3)
    result = azure.release("v2")
    assert result.returncode == 0, result.stdout + result.stderr
    assert azure.live() == ["v2", "v2"]
    assert any("ca-api--v1=90 ca-api--v2=10" in line for line in azure.state["log"])
    assert azure.state["apps"]["ca-api"]["tags"] == {"liveVersion": "v2", "previousVersion": "v1"}
    assert azure.state["apps"]["ca-api"]["revisions"] == {"ca-api--v1": False, "ca-api--v2": True}


def test_half_of_the_google_settings_stops_the_release_before_anything_changes(azure: Azure) -> None:
    result = azure.release("v2", GOOGLE_CLIENT_ID="id")
    assert result.returncode == 1
    assert "GOOGLE_CLIENT_SECRET" in result.stdout + result.stderr
    assert azure.live() == ["v1", "v1"] and not azure.state["log"]
    assert azure.release("v2", GOOGLE_CLIENT_ID="id", GOOGLE_CLIENT_SECRET="s").returncode == 0


def test_an_older_version_approved_late_does_not_replace_a_newer_one(azure: Azure) -> None:
    # Stands in for the history: "git merge-base --is-ancestor OLD NEW" succeeds when OLD came first.
    git = azure.bin / "git"
    git.write_text('#!/usr/bin/env bash\n[[ $1 == merge-base && $3 < $4 ]]\n')
    git.chmod(0o755)
    result = azure.release("v0")
    assert result.returncode != 0
    assert "v1 is live and newer than v0" in result.stderr
    assert azure.live() == ["v1", "v1"]
    assert not any("deployment" in line for line in azure.state["log"])
    assert azure.release("v2").returncode == 0


def test_the_first_release_has_nothing_to_compare_with(azure: Azure) -> None:
    azure.save(apps={})
    result = azure.release("v1")
    assert result.returncode == 0, result.stdout + result.stderr
    assert azure.live() == ["v1", "v1"]


def test_releasing_the_same_version_again_is_harmless(azure: Azure) -> None:
    result = azure.release("v1")
    assert result.returncode == 0, result.stdout + result.stderr
    assert azure.live() == ["v1", "v1"]
    assert azure.state["apps"]["ca-api"]["revisions"]["ca-api--v1"]


def test_a_failed_database_update_changes_nothing(azure: Azure) -> None:
    azure.save(migration="Failed")
    assert azure.release("v2").returncode != 0
    assert azure.live() == ["v1", "v1"]
    assert list(azure.state["apps"]["ca-api"]["revisions"]) == ["ca-api--v1"]


@pytest.mark.parametrize(
    "problem",
    [
        {"unhealthy": ["v2"]},
        {"dead": ["v2"]},
        {"dies_in_canary": ["v2"]},
        {"requests": 200, "errors": 10},
    ],
    ids=["never-healthy", "does-not-answer", "breaks-under-traffic", "returns-errors"],
)
def test_a_bad_version_never_keeps_users(azure: Azure, problem: dict[str, Any]) -> None:
    azure.save(**problem)
    result = azure.release("v2")
    assert result.returncode != 0
    assert "Users are on ca-api--v1" in result.stdout
    assert result.stdout.count("Returning all users") == 1
    assert azure.live() == ["v1", "v1"]
    assert azure.state["apps"]["ca-api"]["revisions"]["ca-api--v1"]


def test_rollback_returns_to_the_previous_version(azure: Azure) -> None:
    assert azure.release("v2").returncode == 0
    result = azure.run("rollback.sh")
    assert result.returncode == 0, result.stdout + result.stderr
    assert azure.live() == ["v1", "v1"]
    assert azure.state["apps"]["ca-api"]["revisions"] == {"ca-api--v1": True, "ca-api--v2": False}


def test_rollback_can_name_an_older_version(azure: Azure) -> None:
    assert azure.release("v2").returncode == 0
    assert azure.release("v3").returncode == 0
    assert azure.run("rollback.sh", VERSION="v1").returncode == 0
    assert azure.live() == ["v1", "v1"]


@pytest.mark.parametrize("version", ["v9", "v2"], ids=["unknown", "already-live"])
def test_rollback_refuses_a_version_that_makes_no_sense(azure: Azure, version: str) -> None:
    assert azure.release("v2").returncode == 0
    assert azure.run("rollback.sh", VERSION=version).returncode != 0
    assert azure.live() == ["v2", "v2"]


def test_rollback_during_a_trial_stops_the_trial_and_the_release(azure: Azure) -> None:
    with ThreadPoolExecutor() as pool:
        release = pool.submit(azure.release, "v2", WATCH_SECONDS="5")
        deadline = time.monotonic() + 30
        while "ca-api--v2=10" not in azure.file.read_text() and time.monotonic() < deadline:
            time.sleep(0.1)
        rollback = azure.run("rollback.sh")
        assert rollback.returncode == 0, rollback.stdout + rollback.stderr
        assert "Stopping the trial" in rollback.stdout
        assert release.result().returncode != 0
    assert azure.live() == ["v1", "v1"]


def test_a_release_keeps_your_own_address(azure: Azure) -> None:
    mine = {"name": "play.example.com", "certificateId": "/cert/1", "bindingType": "SniEnabled"}
    apps = azure.state["apps"]
    apps["ca-api"]["domains"] = [mine, {"name": "unfinished.example.com", "certificateId": None, "bindingType": "Disabled"}]
    azure.save(apps=apps)
    result = azure.release("v2")
    assert result.returncode == 0, result.stdout + result.stderr
    assert azure.state["apps"]["ca-api"]["domains"] == [mine]
