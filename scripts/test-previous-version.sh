#!/usr/bin/env bash
# Proves that a rollback is safe: the version before this one must still work with the new database.
# Needs this version running in containers: docker compose up --build --wait api
set -euo pipefail
cd "$(dirname "$0")/.."

# In a pull request, the parent is main. On main, it is the version released before.
if ! commit=$(git rev-parse --verify --quiet "${1:-HEAD^1}^{commit}"); then
  echo "There is no earlier version to test."
  exit 0
fi

previous=$(mktemp -d)
trap 'git worktree remove --force "$previous"' EXIT
git worktree add --quiet --detach "$previous" "$commit"
cp .env "$previous/.env"

export TAG=previous
docker compose --project-directory "$previous" build api analysis
# No "migrate" here: the database keeps the changes that this version made.
docker compose up --detach --no-build --no-deps --wait api analysis

echo "Running the end-to-end tests of ${commit::8} on the new database"
TOKEN=$(scripts/dev-token.py ci) BASE_URL=http://localhost:8080 EXPECTED_VERSION=previous \
  python3 "$previous/tests/e2e/journeys.py"
