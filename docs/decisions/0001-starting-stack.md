# 1. Starting stack

**Decided:** Azure Container Apps, PostgreSQL 18, .NET 10 for the API, Python for a private service, Bicep, GitHub Actions.

- **Container Apps, not Kubernetes.** It gives HTTPS, private networking, scaling and traffic splitting without a cluster to run.
- **.NET 10, not 11.** Both are supported until November 14, 2028, and libraries have had a year longer to settle on 10.
- **Database identity, not passwords.** Nothing to leak or rotate. The API's identity can change rows but not tables. Only the migration job can change tables.
- **A script moves traffic, not Bicep.** Bicep starts each version with no users. The script moves them after checks pass, and returns them if a check fails.

Copy this file for the next decision: what was decided, why, and what would change your mind.
