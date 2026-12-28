# Idea-to-production checklist

Dec 26, 2026

Copy this checklist into each new project and work top to bottom. Items marked **(later)** can wait until you have real users. Everything else should be done before launch.

## Default stack

Start from these choices and change one only when the project gives you a reason.

| Area | Default | Change it when |
| --- | --- | --- |
| Cloud | Azure Container Apps | You need full Kubernetes control |
| Main language | .NET 10 for the public API, database work and anything that must be fast | The project is mostly data or AI work with little API |
| Second language | Python, as a private service behind the API | No library you need depends on it: leave it out |
| Database | Azure Database for PostgreSQL, version 18 | You want Supabase’s built-in auth, storage and realtime |
| Source and CI/CD | GitHub Team with GitHub Actions | The repo is public, where the Free plan is enough |
| Infrastructure | Bicep, stored in the repo | You add a second cloud: use Terraform or OpenTofu |
| Images | Azure Container Registry | You publish images for others: use GitHub Container Registry |

**.NET version.** Versions 10 and 11 are [both supported until November 14, 2028](https://dotnet.microsoft.com/platform/support/policy). Version 10 has had a year longer for libraries and fixes to settle, so start there.

**.NET or Python.** Let the library decide. Choose Python for AI models, data analysis and document processing, and .NET for the rest. Keep one owner of the database: the .NET API.

**PostgreSQL version.** Azure [fully supports version 18](https://learn.microsoft.com/en-us/azure/postgresql/configure-maintain/concepts-version-policy). Version 19 is still in preview there.

## What the project template covers

The Azure project template does much of this checklist for you. These parts still need you in each project.

| Section | Built into the template | Left for you |
| --- | --- | --- |
| 1. Idea and scope | Nothing | All of it |
| 2. Repository | Branch rules, Dependabot, read-only tokens, secret scan | Two-factor sign-in, code owners |
| 3. Code and containers | All, except pre-commit hooks | Your features |
| 4. Database | Migrations, separate roles, private access, no passwords, backups | A practice restore |
| 5. Tests | Unit, integration, access, component, browser, accessibility and end-to-end tests, 80% coverage limit | Tests for your features, load tests |
| 6. Vulnerability gates | Every gate in the table | Image signing, penetration test |
| 7. Cloud foundation | Identities, no stored keys, budget alerts | Separate subscriptions, admin account protection |
| 8. Networking | Private network, database firewall, encryption between services | Web application firewall, outbound filtering |
| 9. App security | Sign-in with a secure cookie, forgery protection, deny by default, rate limits, headers | Sign-up for outside customers |
| 10. Release | Deploy on merge, gradual release, rollback | One practice rollback |
| 11. Operations | Logs, error and uptime alerts, runbook | Privacy policy, incident plan |
| 12. Health data | Nothing | All of it, when it applies |

## Is Supabase a good choice?

Supabase is a good choice for prototypes and for apps that use its auth, storage and realtime features. If your own containers in AWS or Azure only need a database, use that cloud’s managed PostgreSQL. It sits on your private network, under the same access control and billing.

|  | Supabase Pro | Supabase Team | Amazon RDS or Azure Database for PostgreSQL |
| --- | --- | --- | --- |
| Starting price | $25/month | $599/month | Pay for instance size and storage |
| Auth, storage, realtime | Included | Included | Build or buy separately |
| Private network connection | Not available | PrivateLink (AWS) | Built in |
| Daily backup retention | 7 days | 14 days | You configure it |
| Point-in-time recovery | $100/month per 7 days kept | $100/month per 7 days kept | Built in |
| Health data (HIPAA) | Not available | Paid add-on plus signed agreement | Under your cloud agreement |

Supabase figures are from its [pricing page](https://supabase.com/pricing.md) and [shared responsibility guide](https://supabase.com/docs/guides/deployment/shared-responsibility-model). To keep the option to move, use plain SQL migrations and keep business logic out of Supabase-only features.

## 1. Idea and scope

- [ ] Write one paragraph: who has the problem, what they do today, and what the first version changes
- [ ] List what the first version will not do
- [ ] Classify the data you will hold: public, internal, personal, payment or health
- [ ] If it holds health data, add section 12 to this project now
- [ ] Sketch the services, data stores and outside APIs on one page
- [ ] Spend 30 minutes on a threat model: what would an attacker want, and how would they get it?
- [ ] Set targets for uptime, response time, acceptable data loss and time to recover
- [ ] Set a monthly cost ceiling

## 2. GitHub repository

On a private repo, branch rules need [GitHub Team](https://github.com/pricing) ($4 per user per month). The Free plan covers them only on public repos.

- [ ] Create the repo from your template, private by default
- [ ] Require two-factor authentication or passkeys for everyone with access
- [ ] Add README, LICENSE, SECURITY.md, CODEOWNERS, .gitignore, .dockerignore and a pull request template
- [ ] Protect `main` with a ruleset: pull request required, status checks required, no force push, no deletion
- [ ] Require one approval if you have a teammate. Working alone, require checks only, because you cannot approve your own pull request
- [ ] Turn on Dependabot alerts, security updates and version updates
- [ ] Turn on secret push protection, or add a Gitleaks pre-commit hook if your plan does not include it
- [ ] Set the default `GITHUB_TOKEN` permission to read-only
- [ ] Start a `docs/decisions` folder with one short note per major choice

## 3. Local code and containers

- [ ] One command starts everything: `docker compose up` runs the app, PostgreSQL and any queue
- [ ] Run the same PostgreSQL major version locally as in production
- [ ] Commit `.env.example`, and never commit `.env`
- [ ] Fail at startup with a clear message when a required setting is missing
- [ ] Commit the lockfile and install from it exactly (`npm ci`, `uv sync --locked` or similar)
- [ ] Use a multi-stage Dockerfile, so build tools stay out of the final image
- [ ] Pin the base image by digest and choose a slim or distroless one
- [ ] Run as a non-root user, with a read-only filesystem and no added Linux capabilities
- [ ] Keep secrets out of image layers and build arguments
- [ ] Add separate liveness and readiness endpoints
- [ ] Handle SIGTERM: stop taking requests, finish current work, then exit
- [ ] Write logs to stdout as JSON
- [ ] Add pre-commit hooks for formatting, linting and secret scanning

## 4. PostgreSQL database

- [ ] Manage every schema change with a migration tool, reviewed in a pull request
- [ ] Make migrations backward compatible: add first, deploy, then remove in a later release
- [ ] Use separate database roles for migrations, the app and read-only access
- [ ] Never let the app connect as the owner or superuser
- [ ] Turn off public access, require TLS and verify the server certificate
- [ ] Use connection pooling, and set limits for connections, statement time and lock time
- [ ] Turn on encryption at rest, automated backups, point-in-time recovery and deletion protection
- [ ] Restore a backup into a scratch database and record how long it took
- [ ] Use synthetic data outside production, never a copy of real user data
- [ ] Enforce tenant or user isolation, with row-level security where it fits
- [ ] Turn on slow-query logging and index the queries you actually run
- [ ] Add a multi-zone standby **(later, unless your uptime target needs it)**

**If you choose Supabase**, also complete its [security checklist](https://supabase.com/docs/guides/security/production-checklist):

- [ ] Enable row-level security on every table, and test the policies as a normal user
- [ ] Turn on SSL enforcement and network restrictions
- [ ] Require multi-factor sign-in for the organization, and add a second owner
- [ ] Keep the service role or secret key on the server only
- [ ] Use a paid plan: Free projects pause after a week of inactivity and have no automatic backups

## 5. CI pipeline and tests

These run on every pull request, and a failure blocks the merge. Aim for under 10 minutes in total, so nobody is tempted to skip them. Keep most tests at the unit level, fewer at integration, and only a handful end to end.

- [ ] Formatting, linting and type checks
- [ ] Unit tests for business rules
- [ ] Integration tests against a real PostgreSQL container, not a mock
- [ ] Migration test: apply all migrations to an empty database, then to the previous release’s schema
- [ ] Rollback test: run the previous version’s tests against the new schema
- [ ] Browser tests in light, dark and phone layouts, failing on any console error or accessibility problem
- [ ] Access tests: user A cannot read or change user B’s data
- [ ] API contract tests wherever one service calls another
- [ ] End-to-end tests for the three to five journeys that matter most
- [ ] Build the production image once and start it as a smoke test
- [ ] Make each of these a required check in the `main` ruleset
- [ ] Lock workflow dependencies with a [workflow lockfile](https://github.blog/changelog/2026-10-28-github-actions-workflow-lockfiles-are-generally-available), or pin every action to a full commit SHA
- [ ] Avoid `pull_request_target`, and never run untrusted pull request code with secrets available
- [ ] Load test the main endpoints at twice the expected traffic **(later)**
- [ ] Require tests for changed code, for example 80% coverage of changed lines, rather than chasing a total
- [ ] Add a failing test for every bug before fixing it
- [ ] Fix or remove flaky tests within a week, because people learn to ignore a gate that cries wolf

## 6. Vulnerability gates

Each gate blocks the merge or the deploy. A gate that only warns gets ignored.

| Gate | Tools to choose from | Blocks when | Runs on |
| --- | --- | --- | --- |
| Secrets | GitHub Secret Protection, Gitleaks | Any verified secret is found | Commit and pull request |
| Your code | CodeQL, Semgrep | A new high or critical finding | Pull request |
| Dependencies | Dependabot, Snyk, OSV-Scanner | A critical or high issue with a fix available | Pull request and daily |
| Container image | Trivy, Grype, Docker Scout | A critical or high issue with a fix available | Image build and daily |
| Infrastructure code | Checkov, Trivy | Public database, open port or missing encryption | Pull request |
| Workflows | zizmor, actionlint | Unpinned action or unsafe trigger | Pull request |
| Running app | OWASP ZAP baseline scan | A new high-risk alert | After each staging deploy |

On private repos, [CodeQL code scanning and push protection are paid add-ons](https://docs.github.com/en/code-security/getting-started/github-security-features). Semgrep and Gitleaks are the lower-cost substitutes.

- [ ] Choose one tool per row and make it a required check
- [ ] Add one independent third-party scanner, so a single vendor’s blind spot does not become yours
- [ ] Pin the scanners too. In March 2026, attackers [hijacked Trivy’s GitHub Action tags](https://github.com/aquasecurity/trivy/security/advisories/GHSA-69fq-xp46-6x23) to steal pipeline secrets
- [ ] Give scanner jobs read-only permissions and no cloud credentials
- [ ] Generate a software bill of materials (SBOM) for each release image
- [ ] Sign release images, and verify the signature before deploy **(later)**
- [ ] Record every exception with an owner, a reason and an expiry date
- [ ] Set fix deadlines, for example 7 days for critical and 30 days for high
- [ ] Review the app against the [OWASP Top 10:2025](https://top10.owasp.org/2025/0x00_2025-Introduction/)
- [ ] Commission an outside penetration test before handling sensitive data at scale **(later)**

## 7. Cloud foundation

- [ ] Use separate Azure subscriptions for production and everything else
- [ ] Protect the root or global admin account with a hardware key or passkey, then stop using it day to day
- [ ] Sign people in through single sign-on, with no shared users
- [ ] Define all infrastructure in code, with remote encrypted state and locking
- [ ] Let GitHub Actions sign in with [OpenID Connect](https://docs.github.com/en/actions/reference/security/secure-use), with no stored cloud keys
- [ ] Restrict that trust to your exact repository and environment
- [ ] Give each service its own managed identity with minimum permissions
- [ ] Use identities instead of secrets where you can, store the rest in Azure Key Vault, and rotate them
- [ ] Turn on audit logs (Azure Activity Log) and threat detection (Defender for Cloud)
- [ ] Set budget alerts at 50%, 80% and 100% of the cost ceiling
- [ ] Tag every resource with project, environment and owner

## 8. Networking, firewall and service communication

Only the edge is public. Every other component accepts traffic from one named source and nothing else.

```mermaid
flowchart TD
  U[Users on the internet] --> E["Edge: CDN and WAF"]
  subgraph V[Virtual network]
    subgraph P[Public subnet]
      LB["Load balancer<br/>accepts only the edge, port 443"]
      N["NAT or firewall<br/>outbound only, fixed IP"]
    end
    subgraph A[Private app subnet]
      API["API service<br/>accepts only the load balancer"]
      I["Internal service<br/>accepts only the API service"]
    end
    subgraph D[Private data subnet]
      DB["PostgreSQL<br/>accepts only app services, port 5432"]
      S["Secrets and storage<br/>reached by private endpoint"]
    end
  end
  E --> LB --> API --> DB
  API -->|TLS + token| I --> S
  I --> N --> X["Outside APIs<br/>approved hosts only"]
```

Arrows show who may open a connection. Any path not drawn is denied. The API service reaches secrets and outside APIs the same way the internal service does.

**Network and firewall**

- [ ] Use one virtual network per environment, with address ranges that do not overlap
- [ ] Deny inbound traffic by default, then allow each source by security group or subnet instead of wide IP ranges
- [ ] Put a web application firewall, rate limits and DDoS protection at the edge
- [ ] Block direct access to the load balancer, so nobody can bypass the edge
- [ ] Redirect HTTP to HTTPS, require TLS 1.2 or newer, and renew certificates automatically
- [ ] Close SSH, RDP and database ports to the internet. Use Azure Bastion for access
- [ ] Reach the database, secrets, storage and registry through private endpoints
- [ ] Restrict outbound traffic to the hosts the app needs
- [ ] Turn on network flow logs
- [ ] Scan your public IPs and domains from outside to confirm only port 443 (and the 80 redirect) answers

**Between services**

- [ ] Start with one deployable service, and split only when scaling or ownership demands it
- [ ] Encrypt service-to-service traffic, including inside the private network
- [ ] Authenticate every call with a workload identity or short-lived token. Being on the network is not proof of identity
- [ ] Authorize every call: list which service may call which endpoint
- [ ] Use private DNS names, never hard-coded IP addresses
- [ ] Set a timeout on every call, and retry with backoff and jitter only when repeating is safe
- [ ] Use a queue with a dead-letter queue for slow or retryable work, and make handlers idempotent
- [ ] Pass a trace ID through every call

**Cloud settings that are easy to miss**

| Topic | What to know on Azure |
| --- | --- |
| Network choice | Supply your own virtual network when you create the environment. The [network type cannot change later](https://learn.microsoft.com/en-us/azure/container-apps/networking) |
| Encryption between services | [Off by default](https://learn.microsoft.com/azure/container-apps/ingress-environment-configuration). Turn on peer-to-peer encryption. It does not control which app may call which |
| Firewall rules | On a public environment, network security groups [do not filter internet traffic](https://learn.microsoft.com/en-us/azure/container-apps/firewall-integration), because it arrives through the public endpoint. Use a web application firewall for that |
| Web application firewall | Front Door Premium, [from $330 per month](https://azure.microsoft.com/en-in/pricing/details/frontdoor/) |
| Fixed outbound address | NAT Gateway |
| GitHub sign-in to Azure | Repos created since July 15, 2026 [identify themselves with permanent IDs](https://learn.microsoft.com/entra/workload-id/workload-identities-github-immutable-subjects). Trust rules copied from older guides fail |

## 9. Application security

- [ ] Use a proven identity provider, and do not write your own password storage
- [ ] Offer multi-factor sign-in, and require it for admins
- [ ] Check authorization on the server for every request, denying by default
- [ ] Validate all input against a schema, and use parameterized SQL only
- [ ] Set secure, HttpOnly, SameSite cookies, and protect forms against CSRF
- [ ] Set security headers (CSP, HSTS, frame options) and a strict CORS allowlist
- [ ] Rate limit sign-in, sign-up, password reset and costly endpoints
- [ ] Restrict file uploads by type and size, and store them outside the web root
- [ ] Return generic errors to users, and keep the detail in logs
- [ ] Keep passwords, tokens and personal data out of logs
- [ ] If the app calls an AI model: treat model output as untrusted, limit what its tools can do, cap spend, and confirm the vendor’s data terms

## 10. Deployment and release

A check-in deploys itself to staging, and to production once you approve it. A failed gate stops the release before users see it.

```mermaid
flowchart TD
  A[Push a branch, open a pull request] --> B["Pull request gates<br/>unit and integration tests, scans, image build"]
  B --> C[Merge to main deploys to staging] --> D["Staging gates<br/>smoke, end-to-end, security scan"]
  D --> E[Production, small share of traffic] --> F[Production, all traffic]
  B -->|fails| B2[Merge blocked]
  D -->|fails| D2[Release stops, production untouched]
  E -->|fails| E2[Automatic rollback]
  F -->|found later| F2[One-click rollback]
```

**Deploy on check-in**

- [ ] Turn on auto-merge, so a pull request merges itself once every required check passes
- [ ] Deploy each merge to `main` to staging, then on to production
- [ ] Approve production by hand while traffic is low or tests do not cover how the app looks. Remove that step once they do
- [ ] Refuse to release a version older than the live one, so only a rollback goes back
- [ ] Build one image per merge, tag it with the commit SHA, and promote that same digest to production
- [ ] Allow only `main` to deploy to the production environment or read its secrets
- [ ] Queue deployments, so two releases never overlap
- [ ] Run database migrations as a separate step before the new version takes traffic
- [ ] Keep pull requests small, because small releases are easier to check and to undo

**Gates after the merge**

- [ ] Run smoke tests, end-to-end tests and the security scan on staging, and stop the release if any fails
- [ ] Send a small share of production traffic to the new version first
- [ ] Compare its error rate and latency with the old version for 10 minutes before moving all traffic
- [ ] Put risky features behind flags, so turning one off needs no deploy **(later)**

**Rollback**

- [ ] Roll back automatically when the error rate or latency alarm fires during a release
- [ ] Add a manual rollback workflow that takes a version and redeploys its existing image without rebuilding
- [ ] Keep at least the last 10 release images, and protect them from registry cleanup
- [ ] During a gradual release, load a page’s scripts from the version that made the page, and release an endpoint before the screen that needs it
- [ ] Keep the database compatible with the previous version, so rolling back code never needs a schema change
- [ ] Fix a bad migration with a new migration. Use point-in-time recovery only for lost or corrupted data
- [ ] Rehearse a rollback in staging, and keep it under 5 minutes
- [ ] After a rollback, revert the change on `main`, or the next merge ships it again

On Azure Container Apps, a rollback starts the previous revision again and [shifts traffic back to it](https://learn.microsoft.com/azure/container-apps/blue-green-deployment).

To have a person approve each production release, use GitHub’s [required reviewers](https://docs.github.com/en/actions/reference/workflows-and-actions/deployments-and-environments). They are free on public repos, but on private ones they need Enterprise. Put the approval in its own environment, so a rollback never waits for it.

## 11. Operations and launch gate

**Running it**

- [ ] Collect logs, metrics and traces in one place, with OpenTelemetry if you can
- [ ] Set a log retention period, because some defaults never expire
- [ ] Watch four signals per service: traffic, errors, latency and saturation
- [ ] Alert on what users feel, and send alerts to a phone
- [ ] Add an outside uptime check and error tracking
- [ ] Write a one-page runbook: how to deploy, roll back, restore data and rotate each secret
- [ ] Write an incident plan: who decides, who communicates, and where notes go
- [ ] Rehearse a full restore every quarter **(later)**

**Ready to launch when all of these are true**

- [ ] Every gate in section 6 passes on the exact image being released
- [ ] A backup was restored successfully in the last 30 days
- [ ] A deliberately broken change was stopped by the gates, and a rollback was tested in staging
- [ ] A test alert reached a real person
- [ ] An outside scan shows only the ports you expect
- [ ] No default passwords, test accounts or debug modes remain
- [ ] Privacy policy, terms and a data deletion process are published
- [ ] Budget alerts are on

## 12. Add-on: health data

Use this section only when the app stores or processes US patient data. It is an engineering checklist, not legal advice.

- [ ] Confirm with counsel whether you are a covered entity or a business associate
- [ ] Sign a business associate agreement with every vendor that touches the data: cloud, database, logging, email and AI
- [ ] Use only the cloud services that agreement covers
- [ ] Complete and document a risk analysis
- [ ] Collect the minimum data, and develop with synthetic patients only
- [ ] Log every read and change of patient data, and protect those logs from edits
- [ ] Require multi-factor sign-in and encryption everywhere, at rest and in transit
- [ ] Set automatic sign-out and review access every quarter
- [ ] Write a breach notification procedure
- [ ] On Supabase: use Team or above with the [HIPAA add-on, High Compliance setting, point-in-time recovery, SSL enforcement, network restrictions and connection logging](https://supabase.com/docs/guides/platform/hipaa-projects.md)

An update to the HIPAA Security Rule is pending, with publication [projected for July 2027](https://hklaw.com/en/insights/publications/2026/07/hipaa-security-rule-amendments-now-projected-for-july-2027). Check its status when you start a project.

## Keeping it reusable

Turn repeated checklist items into template code, so each new project starts with them already done.

- [ ] Create a GitHub template repo holding the Dockerfile, compose file, workflows, rules and infrastructure modules
- [ ] Store this checklist in it as `docs/production-checklist.md`
- [ ] Move shared CI into reusable workflows, so one fix reaches every project
- [ ] In each project, mark skipped items “not applicable” with a reason instead of deleting them
- [ ] After each launch or incident, add the one item that would have helped
- [ ] Every quarter, recheck versions, prices and scanner choices, and update the date at the top
