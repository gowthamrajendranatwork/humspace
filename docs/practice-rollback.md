# Practise a rollback

Do this on a new project before anyone depends on it. You need production running, with at least two releases. Merge any small change to get a second one.

Each release waits for your approval after staging: open the run and choose **Review deployments**. A rollback does not wait.

Keep this running in a terminal the whole time. It prints the version that answers, once a second:

```bash
URL=https://<your production address>     # shown on the last step of the release run
while true; do echo "$(date +%T) $(curl -s --max-time 5 "$URL/version")"; sleep 1; done
```

## 1. Roll back by hand (about 5 minutes)

1. Note the version printed now.
2. Go to **Actions > rollback > Run workflow**, choose production and leave the version empty.
3. Watch the terminal. The previous version takes over without a gap.
4. Merge any small change to move forward again.

**Notice:** nothing was rebuilt. The old container started again and traffic moved to it. The database did not change at all.

## 2. Watch a release roll itself back (about 25 minutes, mostly waiting)

1. Put a deliberate fault on a branch, then open a pull request and merge it:

   ```bash
   git switch -c practice-bad-release
   git apply docs/practice-bad-release.patch
   git commit -am "Practice: a release that breaks in production"
   git push -u origin HEAD && gh pr create --fill && gh pr merge --auto --squash
   ```

2. Every gate passes and staging is fine, because the fault appears only in production. Some real faults behave this way too.
3. In production the new version starts healthy. Once it gets its 10% of users, about 1 line in 10 in the terminal shows the new version.
4. Two minutes after it started, it breaks. You may see a few empty lines. The release fails three checks in a row and returns everyone to the old version.
5. Open the failed run. The last lines name the version users are on.
6. Undo the change on `main`. Until you do, every release will fail the same way:

   ```bash
   git switch main && git pull
   git switch -c undo-practice && git revert --no-edit "$(git log -1 --format=%H --grep='^Practice: a release')"
   git push -u origin HEAD && gh pr create --fill && gh pr merge --auto --squash
   ```

If the version breaks before it gets any users, the release still stops. That is the check before the 10% step doing its job.

If you have changed `Program.cs` so much that the patch no longer applies, open the patch and copy its few lines in by hand.

## 3. Explain it

Answer these aloud, without notes:

- Why did the tests and staging not catch this? What did?
- How many users could have seen an error, and for how long? What would make that number smaller, and what would that cost?
- Why is the liveness check still green while the version is broken?
- The rollback did not touch the database. When would that be a problem?
