#!/usr/bin/env bash
# Creates or updates one Azure environment, then tells GitHub how to deploy to it.
#   scripts/provision.sh staging
#   scripts/provision.sh production
# Run it from your own computer, signed in with `az login` (Owner on the subscription) and `gh auth login`.
set -euo pipefail
cd "$(dirname "$0")/.."
. scripts/settings.sh

# Checks first, so that a bad region does not leave half an environment behind.
for existing in "$shared" "$group"; do
  [[ $(az group exists -n "$existing") == true ]] || continue
  current=$(az group show -n "$existing" --query location -o tsv)
  [[ $current == "$LOCATION" ]] || {
    echo "$existing is already in $current, and Azure cannot move it to $LOCATION." >&2
    echo "Set LOCATION=$current, or delete the environment first: scripts/teardown.sh $environment" >&2
    exit 1
  }
done

echo "This will create or update $group and $shared in subscription:"
az account show --query '{name:name, id:id}' -o table
read -r -p "These resources cost money every month. Continue? [y/N] " answer
[[ $answer == [yY] ]] || exit 1

for provider in App ContainerRegistry DBforPostgreSQL Insights ManagedIdentity Network OperationalInsights; do
  az provider register --namespace "Microsoft.$provider" --wait -o none
done

# New subscriptions may not create databases in busy regions. Azure's own error for this is hard to understand.
database_allowed() { # location : has version 18, and no restriction
  [[ $(az postgres flexible-server list-skus -l "$1" --only-show-errors -o tsv --query "[0].[
    length(supportedServerVersions[?name=='18']),
    length((supportedFeatures || \`[]\`)[?name=='OfferRestricted' && status=='Enabled'])] | to_string(@)" 2>/dev/null) == '[1,0]' ]]
}
if ! database_allowed "$LOCATION"; then
  echo "Your subscription cannot create a PostgreSQL 18 database in $LOCATION. Looking for regions that work." >&2
  for region in centralus westus3 eastus southcentralus westus2 canadacentral; do
    ! database_allowed "$region" || echo "  LOCATION=$region" >&2
  done
  echo "Put one of these in infra/settings.env, or ask Azure support for access to $LOCATION. Nothing was created." >&2
  exit 1
fi

az group create -n "$shared" -l "$LOCATION" -o none
az group create -n "$group" -l "$LOCATION" -o none

echo "Container registry"
REGISTRY=$(az deployment group create -g "$shared" -n registry -f infra/registry.bicep -p prefix="$PREFIX" --query properties.outputs.name.value -o tsv)
REGISTRY_GROUP=$shared

# GitHub puts these permanent IDs in its tokens, so a renamed or re-created repository cannot inherit access.
GITHUB_SUBJECT=$(gh api "repos/$repo" --jq "\"repo:\(.owner.login)@\(.owner.id)/\(.name)@\(.id):environment:$environment\"")

# A budget's start date cannot change, so keep the first one.
BUDGET_START=$(az resource show -g "$group" --resource-type Microsoft.Consumption/budgets -n "budget-$PREFIX-$environment" \
  --api-version 2023-11-01 --query properties.timePeriod.startDate -o tsv 2>/dev/null || true)
BUDGET_START=${BUDGET_START:0:10}
BUDGET_START=${BUDGET_START:-$(date -u +%Y-%m-01)}
export REGISTRY REGISTRY_GROUP GITHUB_SUBJECT BUDGET_START

echo "Network, database and monitoring. The first run takes 10 to 20 minutes."
deploy_client=$(az deployment group create -g "$group" -n platform -p "infra/$environment.bicepparam" --query properties.outputs.deployClientId.value -o tsv) || {
  echo "If the error above says SkuNotAvailable, $LOCATION has no room for this database size today. To move:" >&2
  echo "  1. scripts/find-region.sh            finds a region that has room" >&2
  echo "  2. scripts/teardown.sh $environment" >&2
  echo "  3. Change LOCATION in infra/settings.env, and run this again." >&2
  exit 1
}

echo "Sign-in registration"
auth_client=$(az ad app list --display-name "$name" --query "[?displayName=='$name'].appId | [0]" -o tsv)
if [[ -z $auth_client ]]; then
  auth_client=$(az ad app create --display-name "$name" --sign-in-audience AzureADMyOrg --query appId -o tsv)
fi
az ad app update --id "$auth_client" --identifier-uris "api://$auth_client" --requested-access-token-version 2
az ad sp show --id "$auth_client" -o none 2>/dev/null || az ad sp create --id "$auth_client" -o none

domain=$(az containerapp env show -g "$group" -n "cae-$name" --query properties.defaultDomain -o tsv)
allow_sign_in_from "$auth_client" "https://ca-api.$domain"

# Lets the API prove to Entra that it is this app, using its managed identity instead of a stored password.
if [[ -z $(az ad app federated-credential list --id "$auth_client" --query "[?name=='api-identity'].id" -o tsv) ]]; then
  tenant=$(az account show --query tenantId -o tsv)
  identity=$(az identity show -g "$group" -n "id-api-$name" --query principalId -o tsv)
  az ad app federated-credential create --id "$auth_client" -o none --parameters @- <<JSON
{
  "name": "api-identity",
  "issuer": "https://login.microsoftonline.com/$tenant/v2.0",
  "subject": "$identity",
  "audiences": ["api://AzureADTokenExchange"]
}
JSON
fi

echo "GitHub environment. Only the main branch may use it."
gh api -X PUT "repos/$repo/environments/$environment" --input - >/dev/null <<'JSON'
{"deployment_branch_policy": {"protected_branches": false, "custom_branch_policies": true}}
JSON
branches=$(gh api "repos/$repo/environments/$environment/deployment-branch-policies" --jq '.branch_policies[].name')
grep -qx main <<<"$branches" ||
  gh api -X POST "repos/$repo/environments/$environment/deployment-branch-policies" -f name=main >/dev/null
set_variable() { gh variable set "$1" --env "$environment" --body "$2"; }
# Not passwords, but stored as secrets so that GitHub hides them in public logs.
set_secret() { gh secret set "$1" --env "$environment" --body "$2"; }
set_secret AZURE_CLIENT_ID "$deploy_client"
set_secret AZURE_TENANT_ID "$(az account show --query tenantId -o tsv)"
set_secret AZURE_SUBSCRIPTION_ID "$subscription"
set_variable RESOURCE_GROUP "$group"
set_variable PREFIX "$PREFIX"
set_variable REGISTRY "$REGISTRY"
set_variable AUTH_CLIENT_ID "$auth_client"

# Asks you before each production release. Only made once, so your own changes to it stay.
if [[ $environment == production && -z $(gh api "repos/$repo/environments" --jq '.environments[] | select(.name == "production-approval") | .name') ]]; then
  gh api -X PUT "repos/$repo/environments/production-approval" --input - >/dev/null <<JSON ||
{"reviewers": [{"type": "User", "id": $(gh api user --jq .id)}], "prevent_self_review": false}
JSON
    echo "GitHub did not accept the approval step. It needs a public repository or GitHub Enterprise. Releases will go to production by themselves."
fi
gh variable set "DEPLOY_${environment^^}" --body true

echo "Done. The next merge to main deploys to $environment."
