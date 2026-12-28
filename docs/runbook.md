# Runbook

## Roll back

**Actions > rollback > Run workflow.** Leave the version empty to return to the previous one. During a release, this stops the trial and keeps everyone on the version they had.

Then revert the bad change on `main`. Otherwise the next merge releases it again.

If GitHub is down, run it from your computer:

```bash
az login
RESOURCE_GROUP=rg-myapp-production scripts/rollback.sh              # or VERSION=v1a2b3c4d in front
```

A rollback changes code, never the database. That is safe as long as each migration also works with the version before it: add first, remove in a later release. The gate runs the previous version on the new database to check this.

The same goes for screens. During a release, a new page may reach the old API, so release an endpoint before the screen that needs it.

To practise before you need it, follow [practice-rollback.md](practice-rollback.md).

## A release failed

Open the failed run. The last lines say which step stopped it and which version users are on.

| Message | Look at |
| --- | --- |
| Database update ended as Failed | Azure portal, Container Apps job `job-migrate`, execution history |
| Did not become healthy | Log query below, for the new version |
| More than 1% of requests failed | Application Insights, Failures |
| AUTOMATIC ROLLBACK FAILED | Run the rollback workflow now |

## Read the logs

In the Log Analytics workspace `log-<prefix>-<environment>`:

```kusto
ContainerAppConsoleLogs
| where TimeGenerated > ago(1h) and ContainerAppName == "ca-api"
| project TimeGenerated, RevisionName, Log
| order by TimeGenerated desc
```

## Restore data

Restoring makes a new server and leaves the old one alone. Pick a time just before the damage:

```bash
az postgres flexible-server restore -g rg-myapp-production -n psql-restored \
  --source-server <current-server> --restore-time 2027-01-15T14:05:00Z
```

Practise this in staging before launch, and write down how long it took. The app finds its server by name, so either copy the lost rows back or point `postgres` in the Bicep files at the restored server and release.

## Sign everyone out

If a sign-in cookie or the `data_protection_keys` table may have leaked, delete the rows in that table as the database administrator, then restart the running version. Everyone signs in again.

## Sign-in does not work

| Message on the Microsoft page or in the `ca-api` log | Fix |
| --- | --- |
| AADSTS50011, redirect address does not match | Run `scripts/provision.sh` again. For your own domain, add `https://<domain>/auth/callback` to the app registration |
| AADSTS70021 or AADSTS700213, no matching federated identity | Run `scripts/provision.sh` again, and wait a few minutes |

## Rotate secrets

There are none to rotate. The database, registry, GitHub and service calls all use identities. If you add a third-party key, write its rotation steps here.
