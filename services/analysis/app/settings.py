"""Settings, read from environment variables and checked at startup."""

from typing import Literal, Self

from pydantic import SecretStr, model_validator
from pydantic_settings import BaseSettings


class Settings(BaseSettings):
    """The service refuses to start when these are missing or do not fit together."""

    app_env: Literal["development", "staging", "production"] = "production"
    app_version: str = "dev"

    # Azure: accept only tokens for this audience, issued to these identities.
    entra_tenant_id: str = ""
    entra_audience: str = ""
    allowed_caller_ids: list[str] = []

    # Local development only.
    dev_token: SecretStr = SecretStr("")

    @model_validator(mode="after")
    def check(self) -> Self:
        """Never allow the development token outside development."""
        if self.app_env == "development":
            if not self.dev_token.get_secret_value():
                msg = "Set DEV_TOKEN for local development"
                raise ValueError(msg)
            return self
        if self.dev_token.get_secret_value():
            msg = "DEV_TOKEN is only for development"
            raise ValueError(msg)
        if not (self.entra_tenant_id and self.entra_audience and self.allowed_caller_ids):
            msg = "Set ENTRA_TENANT_ID, ENTRA_AUDIENCE and ALLOWED_CALLER_IDS"
            raise ValueError(msg)
        return self
