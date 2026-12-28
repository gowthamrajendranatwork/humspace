"""Only the API may call this service. Being on the private network is not enough."""

import secrets
from collections.abc import Callable
from typing import Annotated, Any

import jwt
from fastapi import Depends, HTTPException, status
from fastapi.security import HTTPAuthorizationCredentials, HTTPBearer

from app.settings import Settings

type KeyLookup = Callable[[str], Any]

_bearer = HTTPBearer(auto_error=False)


def entra_keys(tenant_id: str) -> KeyLookup:
    """Fetch and cache the tenant's public signing keys."""
    client = jwt.PyJWKClient(f"https://login.microsoftonline.com/{tenant_id}/discovery/v2.0/keys")
    return lambda token: client.get_signing_key_from_jwt(token).key


def caller_check(settings: Settings, find_key: KeyLookup) -> Callable[..., None]:
    """Build the dependency that guards every business endpoint."""

    def verify(
        credentials: Annotated[HTTPAuthorizationCredentials | None, Depends(_bearer)],
    ) -> None:
        if credentials is None:
            raise HTTPException(status.HTTP_401_UNAUTHORIZED, "Missing token")
        token = credentials.credentials

        if settings.app_env == "development":
            expected = settings.dev_token.get_secret_value()
            if not secrets.compare_digest(token.encode(), expected.encode()):
                raise HTTPException(status.HTTP_401_UNAUTHORIZED, "Invalid token")
            return

        try:
            claims = jwt.decode(
                token,
                find_key(token),
                algorithms=["RS256"],
                audience=settings.entra_audience,
                issuer=f"https://login.microsoftonline.com/{settings.entra_tenant_id}/v2.0",
                options={"require": ["exp", "iss", "aud", "oid"]},
            )
        except jwt.PyJWTError as error:
            raise HTTPException(status.HTTP_401_UNAUTHORIZED, "Invalid token") from error

        if claims["oid"] not in settings.allowed_caller_ids:
            raise HTTPException(status.HTTP_403_FORBIDDEN, "Caller is not allowed")

    return verify
