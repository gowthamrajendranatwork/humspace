# Shared by release.sh and rollback.sh. Needs RESOURCE_GROUP and a signed-in Azure CLI.
# shellcheck shell=bash
# shellcheck disable=SC2034 # Used by the scripts that include this file.
API=ca-api ANALYSIS=ca-analysis
POLL_SECONDS=${POLL_SECONDS:-5}

say() { printf '\n==> %s\n' "$*"; }
fail() { printf '::error::%s\n' "$*" >&2; return 1; }

app() { az containerapp show -g "$RESOURCE_GROUP" -n "$1" --query "$2" -o tsv; }

# The revision that serves users now. Empty when the app does not exist yet.
stable_revision() {
  local found
  found=$(az containerapp list -g "$RESOURCE_GROUP" --query "[?name=='$1'].name" -o tsv) || return 1
  [[ -n $found ]] || return 0
  app "$1" 'max_by(properties.configuration.ingress.traffic, &weight).revisionName'
}

# How many revisions share user traffic. More than one means a release is being tried out.
# shellcheck disable=SC2016 # The backquotes belong to the Azure query.
serving_count() { app "$API" 'length(properties.configuration.ingress.traffic[?weight > `0`])'; }

set_traffic() { # app revision=weight...
  local name=$1
  shift
  az containerapp ingress traffic set -g "$RESOURCE_GROUP" -n "$name" --revision-weight "$@" -o none
}

wait_healthy() { # app revision
  local state
  for _ in $(seq 1 "${HEALTH_ATTEMPTS:-60}"); do
    state=$(az containerapp revision show -g "$RESOURCE_GROUP" -n "$1" --revision "$2" --query properties.healthState -o tsv)
    [[ $state == Healthy ]] && return 0
    sleep "$POLL_SECONDS"
  done
  fail "$2 did not become healthy (last state: ${state:-unknown})"
}

# Each revision has its own address, which works even when it receives no user traffic.
revision_url() {
  printf 'https://%s' "$(az containerapp revision show -g "$RESOURCE_GROUP" -n "$1" --revision "$2" --query properties.fqdn -o tsv)"
}

probe() { # url version : ready, the right version, and answering within 5 seconds
  curl -fsS --max-time 5 -o /dev/null "$1/health/ready" &&
    [[ $(curl -fsS --max-time 5 "$1/version") == *"\"$2\""* ]]
}

wait_for_version() { # url version
  for _ in $(seq 1 24); do
    probe "$1" "$2" 2>/dev/null && return 0
    sleep "$POLL_SECONDS"
  done
  fail "$1 is not answering as version $2"
}

remember() { # live previous : read by the next rollback
  az tag update --resource-id "$(app "$API" id)" --operation Merge --tags liveVersion="$1" previousVersion="$2" -o none
}

# Stopped revisions cost nothing and can be started again in seconds.
stop_revision() { # app revision
  [[ -z $2 ]] || az containerapp revision deactivate -g "$RESOURCE_GROUP" -n "$1" --revision "$2" -o none ||
    echo "::warning::Could not stop $2. It has no traffic, so users are not affected."
}
