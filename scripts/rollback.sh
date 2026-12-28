#!/usr/bin/env bash
# Returns all users to an earlier version. Nothing is rebuilt: the same containers start again.
# VERSION is optional. Without it, this goes back to the version before the current one.
# If a new version is still being tried on a share of users, this stops the trial instead.
set -Eeuo pipefail
cd "$(dirname "$0")/.."
. scripts/lib.sh
: "${RESOURCE_GROUP:?}"

if [[ -z ${VERSION:-} && $(serving_count) -gt 1 ]]; then
  current=$(stable_revision "$API")
  say "Stopping the trial. Returning all users to $current"
  set_traffic "$API" "$current=100"
  set_traffic "$ANALYSIS" "$ANALYSIS--${current##*--}=100"
  exit 0
fi

bad_api=$(stable_revision "$API")
bad_analysis=$(stable_revision "$ANALYSIS")
target=${VERSION:-$(app "$API" 'tags.previousVersion')}
[[ -n $target && $target != None ]] || { fail "No previous version is recorded. Name one."; exit 1; }
[[ $API--$target != "$bad_api" ]] || { fail "$target is already live."; exit 1; }

# Check both exist before changing anything.
for name in "$API" "$ANALYSIS"; do
  known=$(az containerapp revision list -g "$RESOURCE_GROUP" -n "$name" --all --query "[].name" -o tsv)
  grep -qx -- "$name--$target" <<<"$known" || {
    echo "Available versions:"
    echo "${known//"$name--"/  }"
    fail "$target is not available for $name"
    exit 1
  }
done

say "Starting $target"
for name in "$ANALYSIS" "$API"; do
  az containerapp revision activate -g "$RESOURCE_GROUP" -n "$name" --revision "$name--$target" -o none
done
wait_healthy "$ANALYSIS" "$ANALYSIS--$target"
wait_healthy "$API" "$API--$target"

say "Sending all users to $target"
set_traffic "$ANALYSIS" "$ANALYSIS--$target=100"
set_traffic "$API" "$API--$target=100"
wait_for_version "https://$(app "$API" properties.configuration.ingress.fqdn)" "$target"

remember "$target" "${bad_api##*--}" || echo "::warning::Could not record the versions."
stop_revision "$API" "$bad_api"
stop_revision "$ANALYSIS" "$bad_analysis"
say "$target is live again. Revert the bad change on main, or the next merge will release it again."
