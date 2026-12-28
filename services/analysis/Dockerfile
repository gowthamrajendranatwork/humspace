# Build from this folder: docker build services/analysis
FROM python:3.14-slim@sha256:6d1ef73b35eb9aa9e2e268517bc82e2e8ec7a74dbac397b46c70b020331084d0 AS build
WORKDIR /app
RUN pip install --no-cache-dir uv==0.14.0
COPY pyproject.toml uv.lock ./
RUN uv sync --locked --no-dev --compile-bytecode

FROM python:3.14-slim@sha256:6d1ef73b35eb9aa9e2e268517bc82e2e8ec7a74dbac397b46c70b020331084d0
# The app never installs packages, so remove the installer and its vulnerabilities.
RUN pip uninstall -y pip && useradd --system --uid 10001 --no-create-home app
WORKDIR /app
COPY --from=build /app/.venv .venv
COPY app app
USER 10001
ENV PATH=/app/.venv/bin:$PATH PYTHONUNBUFFERED=1 PYTHONDONTWRITEBYTECODE=1
EXPOSE 8080
# One worker per container. Container Apps adds containers when traffic grows.
CMD ["uvicorn", "app.main:production_app", "--factory", "--host", "0.0.0.0", "--port", "8080", "--no-server-header", "--timeout-graceful-shutdown", "20"]
