# Public repository policy

## Keep in Git

Application source, forward migrations and seeds containing synthetic data, dependency manifests/lockfiles, tests and reusable QA runners, empty configuration examples, architecture/traceability documents and dated verification summaries. Screenshots must be deliberately selected, anonymized and current; raw run folders are not portfolio assets.

## Keep local (ignored)

- `qa/accounts.local.json`, private Postman environments, tokens, .env and local-only account notes.
- `qa/evidence/runs/`, `qa/automation/evidence/`, raw defects and test reports, screenshots/videos/HAR/TRX/log output.
- Historical smoke-runner iterations, token-seeding helpers and agent handoff/fix briefs.
- Dependencies, compiled output, IDE/session state, temporary deployment/verification helpers and backups.

The cleanup removes these paths from the Git index only; existing files remain on the operator's machine. Public QA examples contain empty passwords, while runners load local JSON or environment overrides. Real Supabase/database/JWT secrets remain in user-secrets/environment and never enter the frontend bundle.

## Existing-history limitation

An ignore rule and `git rm --cached` do not remove earlier commits or invalidate credentials. Earlier commits contain QA passwords that have been used for local/hosted testing. Treat those values as exposed and replace them before reuse on any deployed service. This publication cleanup does not reset Auth accounts, rewrite published history or force-push. The reachable-history scan found no Supabase secret key, JWT token, private key or GitHub token matching the reviewed patterns; pattern scanning is not a guarantee that every possible secret format is absent.

If a deployed secret is ever found in history, revoke it first, then coordinate a separate history cleanup with collaborators. Do not put raw credential values in an issue, screenshot, example or commit message.
