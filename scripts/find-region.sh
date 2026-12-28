#!/usr/bin/env bash
# Finds Azure regions that have room for the database, by creating a small one in each and deleting it again.
#   scripts/find-region.sh                      tries some common US and Canadian regions
#   scripts/find-region.sh westeurope uksouth   tries these
# Azure's own lists show what a region offers, not whether it has room today. Costs a few cents.
set -euo pipefail
cd "$(dirname "$0")/.."
regions=("$@")
# These regions have several data centers, which the zoneRedundant setting in production needs.
((${#regions[@]})) || regions=(centralus westus3 southcentralus eastus westus2 canadacentral)
. scripts/settings.sh staging
trial=rg-$PREFIX-region-check

echo "This creates a small empty database in each of: ${regions[*]}"
echo "They are in a group of their own, $trial, which is deleted at the end."
read -r -p "Continue? [y/N] " answer
[[ $answer == [yY] ]] || exit 1

[[ $(az group exists -n "$trial") == false ]] || {
  echo "$trial still exists from an earlier run. Wait until it is gone, or run: az group delete -n $trial" >&2
  exit 1
}
az group create -n "$trial" -l "${regions[0]}" -o none
results=$(mktemp -d) run=$(date +%s)
trap 'az group delete -n "$trial" --yes --no-wait; rm -r "$results"' EXIT

echo "Trying. This takes about 10 minutes."
try() { # region
  if az deployment group create -g "$trial" -n "try-$1" -f infra/region-check.bicep -p location="$1" run="$run" -o none 2>"$results/$1"; then
    echo "  $1: has room"
    touch "$results/$1.ok"
  else
    echo "  $1: no ($(grep -oE 'SkuNotAvailable|LocationIsOfferRestricted|[A-Za-z]*(Restricted|Quota)[A-Za-z]*' "$results/$1" | tail -1 || head -c 300 "$results/$1"))"
  fi
}
for region in "${regions[@]}"; do try "$region" & done
wait

for region in "${regions[@]}"; do
  [[ -f $results/$region.ok ]] || continue
  echo "Put this in infra/settings.env: LOCATION=$region"
  echo "Room can run out, so create your environments soon."
  exit 0
done
echo "None of these has room. Name other regions, or try again later." >&2
exit 1
