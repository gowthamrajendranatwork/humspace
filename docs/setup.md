# Setup

You need an Azure subscription where you are **Owner**, and the [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli), [GitHub CLI](https://cli.github.com) and Docker. On Windows, run the scripts in WSL.

> **GitHub plan.** Public repositories get everything here on the Free plan. Private ones need Pro or Team for the branch rules and environments. Without them, the release still runs every gate again before deploying, but nothing stops a red pull request from being merged.

> **Azure free account.** It may allow only one Container Apps environment, and this template needs two. If `provision.sh production` reports that limit, upgrade the subscription to pay-as-you-go. You keep the rest of your credit for its 30 days, but after that your card is charged. Budget alerts warn you; they do not stop spending.

## 1. Create the repository

```bash
gh repo create my-app --private --template gowthamrajendranatwork/FireStarter --clone
cd my-app
scripts/setup-github.sh     # makes the gates binding on main
```

## 2. Create staging

```bash
az login
cp infra/settings.env.example infra/settings.env     # then fill it in
scripts/provision.sh staging
```

If your subscription may not create databases in the region you chose, the script says so before it creates anything, and lists regions that work. New subscriptions often have this limit.

If provisioning stops with `SkuNotAvailable`, the region has no room for the small database today, which Azure does not show in advance. Run `scripts/find-region.sh`: it tries a real database in several regions at once and names one that works. Keep staging and production in the same region.

This creates resources that cost money every month. Check sizes and the budget in `infra/staging.bicepparam` first. Merge any pull request to deploy.

## 3. Create production

When staging works:

```bash
scripts/provision.sh production
```

From then on, each release waits after staging. Look at staging, then open the run and choose **Review deployments > production-approval > Approve and deploy**. GitHub also notifies you. If a newer release reaches this point first, approve that one: an older version cannot replace a newer one.

This is a starting point, not a rule. Approve by hand while the app has little traffic, because the 10-minute watch learns little without real requests, and while your browser tests do not cover how it looks. Once they do, remove yourself under **Settings > Environments > production-approval > Required reviewers**, and every merge goes to production by itself. The approval needs a public repository or GitHub Enterprise.

Two settings cannot be changed later: `zoneRedundant`, and the network address ranges in `infra/platform.bicep`.

Before inviting users, try both safety nets once: open a pull request with a failing test and confirm it cannot merge, then follow [practice-rollback.md](practice-rollback.md).

### Your own address

Azure gives the app a long address. To use your own, pick a name under a domain you own:

```bash
scripts/domain.sh production play.example.com
```

The first run prints two DNS records to add where your domain is registered. You can do that as soon as production is provisioned. After the first release to production, run it again: it checks the records, allows sign-in from the new address, and gets a free certificate that renews itself. Releases and rollbacks keep the address, and the uptime alert watches it from the next release on.

- Leave both DNS records in place, because the certificate needs them to renew. If your domain has CAA records, also allow `digicert.com`.
- A bare `example.com` cannot have the record this needs. Redirect it to `play.example.com` where the domain is registered.
- Delete the records when you delete the environment.

## 4. Make it yours

- Replace the notes feature in `src/Api/Notes` and `src/Web/src/screens`, and keep the owner check.
- Replace the name FireStarter in `src/Web`.
- Add a migration after each model change: `dotnet ef migrations add Name -p src/Api -o Data/Migrations`
- No Python needed? Delete `services/analysis`, `src/Api/Analysis`, and their parts in `infra/apps.bicep`, `docker-compose.yml`, the workflows and the scripts.
- Fill in `.github/CODEOWNERS` when someone joins you.

## Delete it all

When you are done with an environment:

```bash
scripts/teardown.sh production
scripts/teardown.sh staging
```

This deletes the Azure resources, the database with its data, the sign-in registration and the GitHub environment. It cannot be undone, so the script asks you to type the name. The last environment takes the shared image registry with it. Your code stays.

Use it also to move to another region, or to clean up after a setup that failed halfway.

## What this template leaves out

Each of these is on the checklist. Decide on them before launch.

| Missing | Why | When to add it |
| --- | --- | --- |
| Web application firewall | Azure Front Door Premium has a $330 monthly base fee | Before a public launch, or when you hold sensitive data |
| Customer sign-up | People sign in with your own Entra tenant, so only its members can | Before outside users need accounts. Entra External ID fits. Change the `Authentication__` settings, and set `Authentication__Schemes__OpenIdConnect__ClientSecret` from Key Vault, because a managed identity cannot vouch for an app in another tenant |
| Fixed outbound address and outbound filtering | Needs NAT Gateway or Azure Firewall | When a partner needs your address, or data rules require it |
| Private access to the image registry | Needs the Premium registry. Today it is reachable but accepts only approved identities | With health or payment data |
| Standby database | Roughly doubles the database cost | Set `highAvailability = true` when downtime costs more |
| Key Vault | The app has no passwords or keys to store: every connection uses an identity | When a third party gives you an API key |
