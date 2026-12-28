#!/usr/bin/env bash
# Turns on the repository settings that make the quality gates binding. Safe to run again.
# Needs `gh auth login` as a repository admin. Private repositories need GitHub Pro or Team for the branch rules.
set -euo pipefail
repo=$(gh repo view --json nameWithOwner --jq .nameWithOwner)
echo "Setting up $repo"

gh api -X PATCH "repos/$repo" -F allow_auto_merge=true -F allow_squash_merge=true -F allow_merge_commit=false \
  -F allow_rebase_merge=false -F delete_branch_on_merge=true >/dev/null
gh api -X PUT "repos/$repo/actions/permissions/workflow" -f default_workflow_permissions=read -F can_approve_pull_request_reviews=false
gh api -X PUT "repos/$repo/vulnerability-alerts"
gh api -X PUT "repos/$repo/automated-security-fixes"

# Free on public repositories, paid on private ones.
if [[ $(gh api "repos/$repo" --jq .private) == false ]]; then
  gh api -X PATCH "repos/$repo" --input - >/dev/null <<'JSON'
{"security_and_analysis": {"secret_scanning": {"status": "enabled"}, "secret_scanning_push_protection": {"status": "enabled"}}}
JSON
  gh api -X PUT "repos/$repo/private-vulnerability-reporting"
  gh api -X PATCH "repos/$repo/code-scanning/default-setup" -f state=configured >/dev/null
fi

# Every change to main needs a pull request with a green "gate" check. Approvals are 0 because you cannot
# approve your own pull request. Raise it to 1 when someone joins you.
existing=$(gh api "repos/$repo/rulesets" --jq '.[] | select(.name == "main") | .id')
method=POST path=repos/$repo/rulesets
[[ -z $existing ]] || { method=PUT; path+=/$existing; }
gh api -X "$method" "$path" --input - >/dev/null <<'JSON'
{
  "name": "main",
  "target": "branch",
  "enforcement": "active",
  "conditions": { "ref_name": { "include": ["~DEFAULT_BRANCH"], "exclude": [] } },
  "rules": [
    { "type": "deletion" },
    { "type": "non_fast_forward" },
    { "type": "required_linear_history" },
    { "type": "pull_request", "parameters": {
        "required_approving_review_count": 0, "dismiss_stale_reviews_on_push": true,
        "require_code_owner_review": false, "require_last_push_approval": false,
        "required_review_thread_resolution": true } },
    { "type": "required_status_checks", "parameters": {
        "strict_required_status_checks_policy": true,
        "required_status_checks": [{ "context": "gate" }] } }
  ]
}
JSON
echo "Done. main now accepts only pull requests with a green gate."
