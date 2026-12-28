# Shared by provision.sh, domain.sh and teardown.sh. Reads infra/settings.env, and works out the names in Azure and GitHub.
# shellcheck shell=bash
# shellcheck disable=SC2034 # Used by the scripts that include this file.
environment=${1:-}
[[ $environment == staging || $environment == production ]] || { echo "Usage: $0 staging|production" >&2; exit 1; }
SETTINGS=${SETTINGS:-infra/settings.env}
[[ -f $SETTINGS ]] || { echo "Copy infra/settings.env.example to infra/settings.env first." >&2; exit 1; }
set -a
# shellcheck source=/dev/null
. "$SETTINGS"
set +a
[[ $PREFIX =~ ^[a-z][a-z0-9]{2,9}$ ]] || { echo "PREFIX must be 3 to 10 lowercase letters or digits, starting with a letter." >&2; exit 1; }

[[ -z ${SUBSCRIPTION:-} ]] || az account set --subscription "$SUBSCRIPTION"
subscription=$(az account show --query id -o tsv)

name=$PREFIX-$environment
shared=rg-$PREFIX-shared
group=rg-$name
repo=$(gh repo view --json nameWithOwner --jq .nameWithOwner)

# Lets Entra send people back to an address after they sign in. Addresses that are already allowed stay.
allow_sign_in_from() { # client address
  local callback=$2/auth/callback callbacks
  mapfile -t callbacks < <(az ad app show --id "$1" --query 'web.redirectUris[]' -o tsv)
  [[ " ${callbacks[*]} " == *" $callback "* ]] || callbacks+=("$callback")
  az ad app update --id "$1" --web-redirect-uris "${callbacks[@]}"
}
