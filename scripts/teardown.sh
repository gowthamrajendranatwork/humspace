#!/usr/bin/env bash
# Deletes everything that provision.sh created for one environment, including its data. There is no undo.
#   scripts/teardown.sh staging
#   scripts/teardown.sh production
# Safe to run again if it stops halfway. The shared image registry goes with the last environment.
set -euo pipefail
cd "$(dirname "$0")/.."
. scripts/settings.sh

exists() { [[ $(az group exists -n "$1") == true ]]; }
if [[ $environment == staging ]]; then other=production; else other=staging; fi

echo "Subscription: $(az account show --query name -o tsv) ($subscription)"
if exists "$group"; then
  echo "This deletes $group, with the database and all its data:"
  az resource list -g "$group" --query '[].{name:name, type:type}' -o table
else
  echo "$group does not exist. This removes what is left of it elsewhere."
fi
exists "rg-$PREFIX-$other" || echo "It also deletes $shared, with every released image, because $other does not exist."
read -r -p "Type $name to delete it for good: " answer
[[ $answer == "$name" ]] || { echo "Nothing was deleted."; exit 1; }

echo "Stopping deployments"
# Without this, the next merge would try to deploy to an environment that is gone.
flag=DEPLOY_${environment^^}
[[ -z $(gh api "repos/$repo/actions/variables" --jq ".variables[] | select(.name == \"$flag\") | .name") ]] ||
  gh variable set "$flag" --body false
if [[ $(gh api "repos/$repo/actions/runs?status=in_progress&per_page=100" --jq '[.workflow_runs[] | select(.name == "release" or .name == "rollback")] | length') != 0 ]]; then
  echo "A release or rollback is running. Wait until it ends, then run this again." >&2
  exit 1
fi

if exists "$group"; then
  if exists "$shared"; then
    echo "Removing this environment's access to the registry"
    mapfile -t identities < <(az identity list -g "$group" --query '[].principalId' -o tsv)
    for registry in $(az acr list -g "$shared" --query '[].id' -o tsv); do
      for identity in "${identities[@]}"; do
        for assignment in $(az role assignment list --scope "$registry" --query "[?principalId=='$identity'].id" -o tsv); do
          az role assignment delete --ids "$assignment"
        done
      done
    done
  fi

  # Only our own lock. If you added another one, deleting the group fails and Azure names it.
  for lock in $(az lock list -g "$group" --query "[?name=='do-not-delete'].id" -o tsv); do
    echo "Unlocking the database"
    az lock delete --ids "$lock"
  done

  # A normal delete keeps the name reserved for 14 days, which would block a fresh start in another region.
  for logs in $(az monitor log-analytics workspace list -g "$group" --query '[].name' -o tsv); do
    echo "Deleting the logs"
    az monitor log-analytics workspace delete -g "$group" -n "$logs" --force --yes -o none
  done

  echo "Deleting $group. This can take 20 minutes."
  az group delete -n "$group" --yes
fi

echo "Deleting the sign-in registration"
for app in $(az ad app list --display-name "$name" --query "[?displayName=='$name'].appId" -o tsv); do
  az ad app delete --id "$app"
done

echo "Deleting the GitHub environment, with its settings"
for each in "$environment" "$environment-approval"; do
  [[ -z $(gh api "repos/$repo/environments" --jq ".environments[] | select(.name == \"$each\") | .name") ]] ||
    gh api -X DELETE "repos/$repo/environments/$each"
done

if ! exists "rg-$PREFIX-$other" && exists "$shared"; then
  echo "Deleting $shared"
  az group delete -n "$shared" --yes
fi

echo "Done. $name is gone. Its last charges can take a day or two to appear in Cost Management."
echo "To start again: scripts/provision.sh $environment"
