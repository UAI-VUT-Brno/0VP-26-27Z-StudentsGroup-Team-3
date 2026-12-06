# `/issue-to-pr` agentic pack

The existing Claude Code skill and five subagents implement an issue, verify and independently review the exact candidate before publication, and optionally review the resulting PR. Human merge/approval remains mandatory. Read `SKILL.md` for the authoritative stage contract.

## Usage

Requires a trusted repository, authenticated GitHub CLI, Git, .NET 10 SDK and Python 3.10+ (standard library only). Start from a clean working tree. Invoke manually:

```text
/issue-to-pr #42
/issue-to-pr #42 --dry-run
/issue-to-pr #42 --base release/1.0
/issue-to-pr #42 --no-review
```

`--dry-run` previews without writes, agents or publication. `--base` selects the trusted remote base. `--no-review` skips only stage 9, never the independent pre-publication review. An explicit original acceptance checklist is required; ambiguity stops the run for human clarification.

## Stages

1. Prepare trusted branch and fresh manifest.
2. Verify exact base (restore with NuGet audit, Release rebuild, full TRX, warnings).
3. Plan against original issue.
4. Implement scoped changes.
5. Check each agent stage against its starting commit; finalize documentation and regenerate actual OpenAPI if affected; commit the clean candidate.
6. Run exact-candidate QA and independently map original acceptance criteria. Repairs are scope-checked and committed separately before repeating stage 5 and stage 6 (four attempts maximum).
7. Separate read-only reviewer checks original issue, candidate, rules and evidence. Run mandatory executable gate.
8. Publish only through `scripts/workflow_gate.py publish`; exact verified SHA, trusted repository, base, head and PR state.
9. Optional fresh post-PR review; recheck identity before one comment. No automatic retry of ambiguous publication/comment, approval or merge.

## Evidence

Every run is isolated in `.issue-to-pr/<issue>/<uuid>/` (ignored by Git). `issue.json` is the original issue, `manifest.json` binds base/rules/issue, and `baseline/` contains actual baseline verification. Each `attempt-N/` records SDK, restore, build/test logs, exit codes, TRX, verification, original AC coverage and independent review. `candidate.json` points to the latest candidate attempt. `docs.md` binds the documentation stage to its exact full SHA. `publication.json` records verified publication or uncertainty. `review-<k>/` remains fresh for optional post-PR review.

Missing/changed evidence, new warnings, incomplete or skipped tests, absent original requirements, blocking reviewer findings, dirty tree, changed candidate, stale base or incorrect repository prevent publication. The orchestrator checks each stage against its own clean starting commit. The helper is an executable safeguard for the prescribed workflow, not an OS sandbox, cryptographic reviewer attestation or GitHub branch protection. Never use an alternative push path to bypass it. Rules/CI/agent changes require explicit human-authorized maintenance.

Offline fixture command (no Git, .NET or network):

```sh
python -B -m unittest discover -s scripts -p test_workflow_gate.py -v
```

See `docs/issue-to-pr.md` for workflow documentation and historical evidence. Historical benchmark/demo evidence is retained in `docs/issue-to-pr.md` and its evidence folders.
