#!/usr/bin/env bash
# Releases one version to one environment. If any step fails, users stay on, or go back to, the version they had.
#
#   1. Update the database schema    2. Start the new version with no traffic, and test it
#   3. Send it a small share         4. Watch it, then send it everything
set -Eeuo pipefail
cd "$(dirname "$0")/.."
. scripts/lib.sh

: "${RESOURCE_GROUP:?}" "${PREFIX:?}" "${ENVIRONMENT:?}" "${VERSION:?}" "${REGISTRY_SERVER:?}"
: "${API_IMAGE:?}" "${ANALYSIS_IMAGE:?}" "${AUTH_CLIENT_ID:?}"
CANARY_PERCENT=${CANARY_PERCENT:-10}
WATCH_SECONDS=${WATCH_SECONDS:-600}
GOOGLE_CLIENT_ID=${GOOGLE_CLIENT_ID:-} GOOGLE_CLIENT_SECRET=${GOOGLE_CLIENT_SECRET:-} OWNER_EMAILS=${OWNER_EMAILS:-}
if [[ -n $GOOGLE_CLIENT_ID && -z $GOOGLE_CLIENT_SECRET || -z $GOOGLE_CLIENT_ID && -n $GOOGLE_CLIENT_SECRET ]]; then
  fail "Google sign-in needs both GOOGLE_CLIENT_ID and GOOGLE_CLIENT_SECRET. See docs/setup.md."
  exit 1
fi

new_api=$API--$VERSION
new_analysis=$ANALYSIS--$VERSION
old_api=$(stable_revision "$API")
old_analysis=$(stable_revision "$ANALYSIS")
say "Releasing $VERSION to $ENVIRONMENT (now live: ${old_api:-nothing})"

# A run that was approved late, or run again, must not replace newer code. Going back is what rollback is for.
if [[ -n $old_api && $old_api != "$new_api" ]] &&
  git merge-base --is-ancestor "${VERSION#v}" "${old_api##*--v}" 2>/dev/null; then
  fail "${old_api##*--} is live and newer than $VERSION. To go back, use the rollback workflow."
  exit 1
fi

undo() {
  ((BASH_SUBSHELL == 0)) || exit 1 # Only the main script undoes a release.
  trap - ERR INT TERM
  set +e
  if [[ -z $old_api || $old_api == "$new_api" ]]; then
    echo "::error::The release failed, and there is no earlier version to return to."
    exit 1
  fi
  say "The release failed. Returning all users to $old_api"
  local undone=0
  set_traffic "$API" "$old_api=100" || undone=1
  [[ -z $old_analysis ]] || set_traffic "$ANALYSIS" "$old_analysis=100" || undone=1
  if ((undone)); then
    echo "::error::AUTOMATIC ROLLBACK FAILED. Run the Rollback workflow now, or see docs/runbook.md."
  else
    echo "::error::$VERSION was not released. Users are on $old_api."
    stop_revision "$API" "$new_api"
    [[ $old_analysis == "$new_analysis" ]] || stop_revision "$ANALYSIS" "$new_analysis"
  fi
  exit 1
}

say "Updating the database schema"
az deployment group create -g "$RESOURCE_GROUP" -n "migrate-$VERSION" -f infra/migrate.bicep -o none -p \
  prefix="$PREFIX" environmentName="$ENVIRONMENT" registryServer="$REGISTRY_SERVER" apiImage="$API_IMAGE"
run=$(az containerapp job start -g "$RESOURCE_GROUP" -n job-migrate --query name -o tsv)
status=Running
for _ in $(seq 1 180); do
  status=$(az containerapp job execution show -g "$RESOURCE_GROUP" -n job-migrate --job-execution-name "$run" --query properties.status -o tsv)
  [[ $status == Running || $status == Processing || $status == Unknown ]] || break
  sleep "$POLL_SECONDS"
done
# Nothing has changed for users yet, so a failure here needs no undo.
[[ $status == Succeeded ]] || { fail "The database update ended as $status. See the job-migrate logs in Azure."; exit 1; }

# Keep your own addresses. See scripts/domain.sh.
domains='[]'
# shellcheck disable=SC2016 # The backquotes belong to the Azure query.
[[ -z $old_api ]] || domains=$(app "$API" 'to_string((properties.configuration.ingress.customDomains || `[]`)[?certificateId].{name:name, certificateId:certificateId, bindingType:bindingType})')

trap undo ERR INT TERM # Also when someone cancels the run.

say "Starting $VERSION with no user traffic"
az deployment group create -g "$RESOURCE_GROUP" -n "apps-$VERSION" -f infra/apps.bicep -o none -p \
  prefix="$PREFIX" environmentName="$ENVIRONMENT" registryServer="$REGISTRY_SERVER" version="$VERSION" \
  apiImage="$API_IMAGE" analysisImage="$ANALYSIS_IMAGE" authClientId="$AUTH_CLIENT_ID" \
  googleClientId="$GOOGLE_CLIENT_ID" googleClientSecret="$GOOGLE_CLIENT_SECRET" ownerEmails="$OWNER_EMAILS" \
  apiStableRevision="$old_api" analysisStableRevision="$old_analysis" customDomains="$domains"
wait_healthy "$ANALYSIS" "$new_analysis"
wait_healthy "$API" "$new_api"
candidate=$(revision_url "$API" "$new_api")
wait_for_version "$candidate" "$VERSION"

# Someone may have rolled back while this release was starting. Their decision wins.
[[ $(stable_revision "$API") == "${old_api:-$new_api}" ]] || fail "Traffic was changed by someone else during this release"

# The private service goes first. Its contract only ever grows, so the old API can use it too.
set_traffic "$ANALYSIS" "$new_analysis=100"

if [[ -n $old_api && $old_api != "$new_api" ]] && ((WATCH_SECONDS > 0)); then
  say "Sending $CANARY_PERCENT% of users to $VERSION and watching for $WATCH_SECONDS seconds"
  set_traffic "$API" "$old_api=$((100 - CANARY_PERCENT))" "$new_api=$CANARY_PERCENT"
  started=$(date -u +%Y-%m-%dT%H:%M:%SZ)
  end=$((SECONDS + WATCH_SECONDS))
  misses=0
  while ((SECONDS < end)); do
    if probe "$candidate" "$VERSION"; then misses=0; else misses=$((misses + 1)); fi
    ((misses < 3)) || fail "$VERSION failed three checks in a row"
    sleep "$POLL_SECONDS"
  done

  # shellcheck disable=SC2016 # The backquotes belong to the Azure query.
  count() { # extra filter
    az monitor metrics list --resource "$(app "$API" id)" --metric Requests --aggregation Total --interval PT1M \
      --start-time "$started" --filter "revisionName eq '$new_api'$1" \
      --query 'sum(value[].timeseries[].data[].total || `[0]`)' -o tsv
  }
  total=$(count '')
  errors=$(count " and statusCodeCategory eq '5xx'")
  total=${total%.*} errors=${errors%.*}
  echo "Real requests to $VERSION: ${total:-0}, server errors: ${errors:-0}"
  # Allow two stray errors, so quiet apps do not roll back on noise. Above that, 1% is the limit.
  if ((${errors:-0} > 2 && ${errors:-0} * 100 > ${total:-0})); then
    fail "More than 1% of requests to $VERSION failed"
  fi
  [[ $(serving_count) == 2 ]] || fail "Traffic was changed by someone else during this release"
fi

say "Sending all users to $VERSION"
set_traffic "$API" "$new_api=100"
live=https://$(app "$API" properties.configuration.ingress.fqdn)
wait_for_version "$live" "$VERSION"
trap - ERR INT TERM

if [[ -n $old_api && $old_api != "$new_api" ]]; then
  remember "$VERSION" "${old_api##*--}" || echo "::warning::Could not record the previous version. Name a version when you roll back."
  stop_revision "$API" "$old_api"
  [[ $old_analysis == "$new_analysis" ]] || stop_revision "$ANALYSIS" "$old_analysis"
fi
[[ -z ${GITHUB_OUTPUT:-} ]] || echo "url=$live" >>"$GITHUB_OUTPUT"
say "$VERSION is live at $live"
