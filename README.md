# FireStarter

A starting point for new projects. Merge a pull request and it goes live by itself, but only if every gate passes.

| Part | What it is |
| --- | --- |
| `src/Web` | React app. The API serves it, so both release and roll back together |
| `src/Api` | Public API in .NET 10. Signs people in and owns the database |
| `services/analysis` | Private Python service. Only the API can call it |
| `infra` | Azure setup in Bicep: private network, PostgreSQL 18, Container Apps, alerts, budget |
| `scripts` | Release, rollback, one-time setup and teardown |
| `.github/workflows` | Quality gates, release, rollback, nightly scan |

The notes feature is only an example. It shows sign-in, per-user data, screens, a database table and a call to Python.

## Run it on your computer

You need Docker. The .NET 10 SDK, Node 24 and [uv](https://docs.astral.sh/uv/) are needed only for development. On Windows, use WSL.

```bash
cp .env.example .env
docker compose up --build --wait api
```

Then open http://localhost:8080. Local sign-in needs no password.

To work on the screens with instant updates, keep the containers running and start `npm ci && npm run dev` in `src/Web`. Add a component with `npx shadcn add <name>`, and change colors in `src/Web/src/index.css`.

```bash
TOKEN=$(scripts/dev-token.py alice) BASE_URL=http://localhost:8080 python3 tests/e2e/journeys.py
```

## Run the tests

```bash
dotnet test --solution App.slnx                              # unit, then integration on a real PostgreSQL
(cd services/analysis && uv run pytest)                      # Python service
(cd src/Web && npm test)                                     # screens, with a stand-in API
(cd src/Web && npm run test:browser)                         # screens in a real browser, needs the containers
scripts/test-previous-version.sh                             # the last version on the new database, needs the containers
uv run --no-project --with pytest --with jmespath pytest scripts/tests   # release and rollback, from the root
```

## How a change reaches users

1. **Pull request.** Tests, code scan, secret scan, dependency and image scan, and an end-to-end run in containers with a real browser, accessibility checks and the previous version. One check named `gate` sums them up, and `main` accepts nothing without it.
2. **Staging.** The merge builds the images once and deploys them, then runs end-to-end tests and a scan of the running app.
3. **Approval.** The release waits until you have looked at staging and approved it. Rollbacks never wait. You can [turn this off](docs/setup.md#3-create-production).
4. **Production.** The same images start with no users, then get 10% for 10 minutes, then everyone. Errors at any point return everyone to the old version.

To go back later: **Actions > rollback > Run workflow**. See [the runbook](docs/runbook.md), or [practise it](docs/practice-rollback.md).

## Start a new project from it

Follow [docs/setup.md](docs/setup.md), then work through [docs/production-checklist.md](docs/production-checklist.md).

## .NET or Python?

Use .NET for the public API, database work and anything that must be fast. Use Python when a library decides it: AI models, data analysis or document processing. Keep the database behind the .NET API, so there is one owner of the data and one set of migrations.
