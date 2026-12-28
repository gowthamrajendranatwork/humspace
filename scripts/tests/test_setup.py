"""Proves that teardown deletes the right things and nothing else, and that provisioning stops early in a bad region."""

import json
import os
import subprocess
import sys
from pathlib import Path
from typing import Any

import pytest

SCRIPTS = Path(__file__).parent.parent


def environment(name: str, *locks: str) -> dict[str, Any]:
    return {"location": "eastus2", "identities": [f"{name}-api", f"{name}-deploy"], "locks": list(locks)}


class Cloud:
    def __init__(self, folder: Path) -> None:
        self.file, self.bin, self.settings = folder / "state.json", folder / "bin", folder / "settings.env"
        self.bin.mkdir()
        for tool in ("az", "gh", "curl"):
            (self.bin / tool).write_text(f"#!{sys.executable}\n" + (Path(__file__).parent / "fake_setup.py").read_text())
            (self.bin / tool).chmod(0o755)
        self.locate("eastus2")
        self.save(dns={}, hosts={}, released=True, full=[])
        self.save(
            groups={
                "rg-demo-shared": {"location": "eastus2"},
                "rg-demo-staging": environment("staging"),
                "rg-demo-production": environment("production", "do-not-delete"),
                "rg-family-photos": {"location": "eastus2"},
            },
            roles=["staging-api", "staging-deploy", "production-api", "production-deploy"],
            apps=["demo-staging", "demo-production", "demo-staging-2"],
            environments=["staging", "production"],
            variables={"DEPLOY_STAGING": "true", "DEPLOY_PRODUCTION": "true"},
            regions=["eastus2", "westus3"], running=0, log=[], callbacks=[], credentials=[],
            approvals=True, reviewers={},
        )

    @property
    def state(self) -> dict[str, Any]:
        state: dict[str, Any] = json.loads(self.file.read_text())
        return state

    def save(self, **changes: Any) -> None:
        self.file.write_text(json.dumps((self.state if self.file.exists() else {}) | changes))

    def locate(self, region: str) -> None:
        self.settings.write_text(f"PREFIX=demo\nLOCATION={region}\nALERT_EMAIL=me@example.com\n")

    def run(self, script: str, name: str, answer: str = "", *more: str) -> subprocess.CompletedProcess[str]:
        env = {"PATH": f"{self.bin}:{os.environ['PATH']}", "FAKE_STATE": str(self.file), "SETTINGS": str(self.settings)}
        return subprocess.run([SCRIPTS / script, name, *more], env=env, input=answer + "\n", capture_output=True, text=True, timeout=60, check=False)


@pytest.fixture
def cloud(tmp_path: Path) -> Cloud:
    return Cloud(tmp_path)


def test_teardown_deletes_one_environment_and_keeps_the_rest(cloud: Cloud) -> None:
    result = cloud.run("teardown.sh", "staging", "demo-staging")
    assert result.returncode == 0, result.stdout + result.stderr
    state = cloud.state
    assert set(state["groups"]) == {"rg-demo-shared", "rg-demo-production", "rg-family-photos"}
    assert state["roles"] == ["production-api", "production-deploy"]
    assert state["apps"] == ["demo-production", "demo-staging-2"]
    assert state["environments"] == ["production"]
    assert state["variables"] == {"DEPLOY_STAGING": "false", "DEPLOY_PRODUCTION": "true"}


def test_the_last_teardown_also_deletes_the_registry(cloud: Cloud) -> None:
    for name in ("production", "staging"):
        result = cloud.run("teardown.sh", name, f"demo-{name}")
        assert result.returncode == 0, result.stdout + result.stderr
    assert set(cloud.state["groups"]) == {"rg-family-photos"}


@pytest.mark.parametrize("answer", ["", "y", "demo-production"])
def test_teardown_needs_the_exact_name(cloud: Cloud, answer: str) -> None:
    before = cloud.state
    assert cloud.run("teardown.sh", "staging", answer).returncode != 0
    assert cloud.state | {"log": []} == before


def test_teardown_waits_for_a_running_release(cloud: Cloud) -> None:
    cloud.save(running=1)
    result = cloud.run("teardown.sh", "staging", "demo-staging")
    assert result.returncode != 0
    assert "release or rollback is running" in result.stderr
    assert "rg-demo-staging" in cloud.state["groups"]


def test_teardown_respects_a_lock_someone_else_added(cloud: Cloud) -> None:
    cloud.save(groups=cloud.state["groups"] | {"rg-demo-staging": environment("staging", "keep-for-audit")})
    assert cloud.run("teardown.sh", "staging", "demo-staging").returncode != 0
    assert "rg-demo-staging" in cloud.state["groups"]


def test_teardown_can_run_again(cloud: Cloud) -> None:
    for _ in range(2):
        result = cloud.run("teardown.sh", "staging", "demo-staging")
        assert result.returncode == 0, result.stdout + result.stderr


def test_provisioning_in_a_restricted_region_creates_nothing_and_names_one_that_works(cloud: Cloud) -> None:
    cloud.save(groups={})
    cloud.locate("centralus")
    result = cloud.run("provision.sh", "staging", "y")
    assert result.returncode != 0
    assert "LOCATION=westus3" in result.stderr
    assert "LOCATION=eastus\n" not in result.stderr
    assert cloud.state["groups"] == {}


def test_provisioning_explains_a_changed_region(cloud: Cloud) -> None:
    cloud.locate("westus3")
    result = cloud.run("provision.sh", "staging", "y")
    assert result.returncode != 0
    assert "teardown.sh staging" in result.stderr


def test_provisioning_reaches_the_end_and_can_run_again(cloud: Cloud) -> None:
    own = "https://play.example.com/auth/callback"
    cloud.save(groups={}, apps=[], environments=[], variables={}, callbacks=[own])
    for _ in range(2):
        result = cloud.run("provision.sh", "staging", "y")
        assert result.returncode == 0, result.stdout + result.stderr
    state = cloud.state
    assert set(state["groups"]) == {"rg-demo-shared", "rg-demo-staging"}
    assert state["apps"] == ["demo-staging"]
    assert state["callbacks"] == [own, "https://ca-api.example.azurecontainerapps.io/auth/callback"]
    assert [c["subject"] for c in state["credentials"]] == ["api-1"]
    assert state["environments"] == ["staging"]
    assert state["variables"]["DEPLOY_STAGING"] == "true"


OWN = "play.example.com"
RECORDS = {
    f"name={OWN}&type=CNAME": {"Answer": [{"data": "ca-api.example.azurecontainerapps.io."}]},
    f"name=asuid.{OWN}&type=TXT": {"Answer": [{"data": "C0DE"}]},
}


@pytest.mark.parametrize("missing", list(RECORDS))
def test_an_own_address_starts_with_the_dns_records(cloud: Cloud, missing: str) -> None:
    cloud.save(dns={k: v for k, v in RECORDS.items() if k != missing})
    result = cloud.run("domain.sh", "production", "", OWN)
    assert result.returncode != 0
    assert "CNAME Record  play  ca-api.example.azurecontainerapps.io\n" in result.stdout
    assert "TXT Record    asuid.play  C0DE\n" in result.stdout
    assert cloud.state["hosts"] == {}


def test_an_own_address_gets_a_certificate_and_sign_in(cloud: Cloud) -> None:
    cloud.save(dns=RECORDS, callbacks=["https://old/auth/callback"])
    for _ in range(2):
        result = cloud.run("domain.sh", "production", "", OWN)
        assert result.returncode == 0, result.stdout + result.stderr
    state = cloud.state
    assert state["hosts"] == {OWN: "SniEnabled"}
    assert state["callbacks"] == ["https://old/auth/callback", f"https://{OWN}/auth/callback"]
    assert sum("hostname bind" in line for line in state["log"]) == 1


@pytest.mark.parametrize("problem", [{"released": False}, {"running": 1}])
def test_an_own_address_waits_for_releases(cloud: Cloud, problem: dict[str, Any]) -> None:
    cloud.save(dns=RECORDS, **problem)
    assert cloud.run("domain.sh", "production", "", OWN).returncode != 0
    assert cloud.state["hosts"] == {}


@pytest.mark.parametrize("host", ["", "example.com", "https://play.example.com", "Play.example.com"])
def test_an_own_address_must_be_a_name_under_a_domain(cloud: Cloud, host: str) -> None:
    assert "Usage" in cloud.run("domain.sh", "production", "", host).stderr


def test_production_waits_for_the_person_who_set_it_up(cloud: Cloud) -> None:
    cloud.save(groups={}, apps=[], environments=[], variables={})
    assert cloud.run("provision.sh", "production", "y").returncode == 0
    assert cloud.state["reviewers"] == {"production": [], "production-approval": [42]}

    cloud.save(reviewers={"production-approval": []})  # They turned it off, so a second run leaves it off.
    assert cloud.run("provision.sh", "production", "y").returncode == 0
    assert cloud.state["reviewers"]["production-approval"] == []

    assert cloud.run("teardown.sh", "production", "demo-production").returncode == 0
    assert cloud.state["environments"] == []


def test_production_works_where_github_has_no_approvals(cloud: Cloud) -> None:
    cloud.save(approvals=False)
    result = cloud.run("provision.sh", "production", "y")
    assert result.returncode == 0, result.stdout + result.stderr
    assert "by themselves" in result.stdout
    assert cloud.state["variables"]["DEPLOY_PRODUCTION"] == "true"


def test_a_full_region_is_explained(cloud: Cloud) -> None:
    cloud.save(groups={}, full=["eastus2"])
    result = cloud.run("provision.sh", "staging", "y")
    assert result.returncode != 0
    assert "scripts/find-region.sh" in result.stderr


def test_finding_a_region_tries_each_one_and_cleans_up(cloud: Cloud) -> None:
    before = cloud.state["groups"]
    cloud.save(full=["centralus"])
    result = cloud.run("find-region.sh", "centralus", "y", "westus3", "eastus")
    assert result.returncode == 0, result.stdout + result.stderr
    assert "centralus: no (SkuNotAvailable)" in result.stdout
    assert "LOCATION=westus3\n" in result.stdout
    assert cloud.state["groups"] == before


def test_finding_no_region_also_cleans_up(cloud: Cloud) -> None:
    before = cloud.state["groups"]
    cloud.save(full=["westus3"])
    assert cloud.run("find-region.sh", "westus3", "y").returncode != 0
    assert cloud.state["groups"] == before
