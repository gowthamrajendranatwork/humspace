"""Application setup."""

import os

from fastapi import Depends, FastAPI

from app.analyze import AnalyzeRequest, AnalyzeResponse, analyze
from app.auth import KeyLookup, caller_check, entra_keys
from app.settings import Settings


def create_app(settings: Settings, find_key: KeyLookup | None = None) -> FastAPI:
    """Build the app. Tests pass their own settings and signing key."""
    app = FastAPI(title="analysis", docs_url=None, redoc_url=None, openapi_url=None)
    guard = caller_check(settings, find_key or entra_keys(settings.entra_tenant_id))

    @app.get("/health/live")
    @app.get("/health/ready")
    def health() -> dict[str, str]:
        return {"status": "ok"}

    @app.get("/version")
    def version() -> dict[str, str]:
        return {"version": settings.app_version}

    @app.post("/analyze", dependencies=[Depends(guard)])
    def run(request: AnalyzeRequest) -> AnalyzeResponse:
        return analyze(request.text)

    return app


def production_app() -> FastAPI:
    """Entry point for uvicorn."""
    if os.environ.get("APPLICATIONINSIGHTS_CONNECTION_STRING"):
        from azure.monitor.opentelemetry import configure_azure_monitor  # noqa: PLC0415

        configure_azure_monitor()
    return create_app(Settings())
