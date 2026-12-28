import time
from typing import Any

import jwt
import pytest
from cryptography.hazmat.primitives.asymmetric import rsa
from fastapi.testclient import TestClient
from pydantic import SecretStr, ValidationError

from app.main import create_app
from app.settings import Settings

KEY = rsa.generate_private_key(public_exponent=65537, key_size=2048)
OTHER_KEY = rsa.generate_private_key(public_exponent=65537, key_size=2048)
AZURE = Settings(
    app_env="staging",
    app_version="v123",
    entra_tenant_id="tenant",
    entra_audience="audience",
    allowed_caller_ids=["the-api"],
)


def token(key: rsa.RSAPrivateKey = KEY, **changes: Any) -> str:  # noqa: ANN401
    claims = {
        "iss": "https://login.microsoftonline.com/tenant/v2.0",
        "aud": "audience",
        "oid": "the-api",
        "exp": int(time.time()) + 60,
    } | changes
    return jwt.encode(claims, key, algorithm="RS256")


@pytest.fixture
def client() -> TestClient:
    return TestClient(create_app(AZURE, lambda _: KEY.public_key()))


def call(client: TestClient, bearer: str | None) -> int:
    headers = {"Authorization": f"Bearer {bearer}"} if bearer else {}
    status: int = client.post(
        "/analyze", json={"text": "Hello world."}, headers=headers
    ).status_code
    return status


def test_the_api_may_call(client: TestClient) -> None:
    response = client.post(
        "/analyze", json={"text": "Hello."}, headers={"Authorization": f"Bearer {token()}"}
    )
    assert response.json() == {"words": 1, "sentences": 1, "top_terms": ["hello"]}


@pytest.mark.parametrize(
    ("bearer", "expected"),
    [
        (None, 401),
        ("not-a-token", 401),
        (token(aud="other"), 401),
        (token(iss="https://evil.example"), 401),
        (token(exp=1), 401),
        (token(OTHER_KEY), 401),
        (token(oid="another-service"), 403),
    ],
    ids=["none", "garbage", "audience", "issuer", "expired", "forged", "other-caller"],
)
def test_everyone_else_is_refused(client: TestClient, bearer: str | None, expected: int) -> None:
    assert call(client, bearer) == expected


def test_health_and_version_are_open(client: TestClient) -> None:
    assert client.get("/health/live").status_code == 200
    assert client.get("/health/ready").status_code == 200
    assert client.get("/version").json() == {"version": "v123"}


def test_too_much_text_is_refused(client: TestClient) -> None:
    response = client.post(
        "/analyze", json={"text": "a" * 20_001}, headers={"Authorization": f"Bearer {token()}"}
    )
    assert response.status_code == 422


def test_development_token() -> None:
    client = TestClient(create_app(Settings(app_env="development", dev_token=SecretStr("dev"))))
    assert call(client, "dev") == 200
    assert call(client, "wrong") == 401


@pytest.mark.parametrize(
    "bad",
    [
        {"app_env": "production"},
        {"app_env": "development"},
        {**AZURE.model_dump(), "dev_token": "dev"},
    ],
    ids=["no-entra", "no-dev-token", "dev-token-in-azure"],
)
def test_unsafe_settings_stop_startup(bad: dict[str, Any]) -> None:
    with pytest.raises(ValidationError):
        Settings(**bad)
