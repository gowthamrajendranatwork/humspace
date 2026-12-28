#!/usr/bin/env bash
# Puts the app on your own address, with a free certificate that renews itself.
#   scripts/domain.sh production play.example.com
# Run it once to see which DNS records to add, and again after adding them. Safe to run as often as you like.
set -euo pipefail
cd "$(dirname "$0")/.."
. scripts/settings.sh
host=${2:-}
[[ $host =~ ^([a-z0-9-]+\.)+[a-z0-9-]+\.[a-z]{2,}$ ]] || {
  echo "Usage: $0 staging|production play.example.com" >&2
  echo "Use lowercase and a name in front of your domain. A bare example.com cannot have the record this needs." >&2
  exit 1
}

target=ca-api.$(az containerapp env show -g "$group" -n "cae-$name" --query properties.defaultDomain -o tsv)
code=$(az containerapp show-custom-domain-verification-id -o tsv | tr -d '"')

lookup() { curl -fsS --max-time 10 "https://dns.google/resolve?name=$1&type=$2"; } # name type
if [[ $(lookup "$host" CNAME) != *"\"$target.\""* || $(lookup "asuid.$host" TXT) != *"$code"* ]]; then
  zone=$(grep -oE '[^.]+\.[^.]+$' <<<"$host")
  short=${host%."$zone"}
  cat <<TEXT
Add these two records where $zone is registered, then run this again. They can take from minutes to an hour to show up.

  Type          Host           Value
  CNAME Record  $short  $target
  TXT Record    asuid.$short  $code

Remove any other record for the host "$short". Do not put a proxy such as Cloudflare in between, because the certificate would fail.
TEXT
  exit 1
fi
echo "The DNS records are right."

[[ -n $(az containerapp list -g "$group" --query "[?name=='ca-api'].name" -o tsv) ]] || {
  echo "Nothing is released to $environment yet. Release once, then run this again." >&2
  exit 1
}
# A release reads the addresses once and writes them back, so one that is added meanwhile would be lost.
[[ $(gh api "repos/$repo/actions/runs?status=in_progress&per_page=100" --jq '[.workflow_runs[] | select(.name == "release")] | length') == 0 ]] || {
  echo "A release is running. Wait until it ends, then run this again." >&2
  exit 1
}

echo "Sign-in"
auth_client=$(az ad app list --display-name "$name" --query "[?displayName=='$name'].appId | [0]" -o tsv)
allow_sign_in_from "$auth_client" "https://$host"

state=$(az containerapp hostname list -g "$group" -n ca-api --query "[?name=='$host'].bindingType | [0]" -o tsv)
if [[ $state != SniEnabled ]]; then
  echo "Address and certificate. This can take 20 minutes."
  [[ -n $state ]] || az containerapp hostname add -g "$group" -n ca-api --hostname "$host" -o none
  az containerapp hostname bind -g "$group" -n ca-api --hostname "$host" --environment "cae-$name" --validation-method CNAME -o none
fi
echo "Done. Open https://$host"
echo "The old address keeps working. People who are signed in there sign in once more on the new one."
