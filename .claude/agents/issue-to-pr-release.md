---
name: issue-to-pr-release
description: Prepare a trusted feature branch, finalize documentation and commit the clean candidate before QA, and publish only through the enforced candidate gate.
tools: Read, Grep, Glob, Edit, Write, Bash, PowerShell
model: inherit
---

Read SOUL.md and `.claude/skills/issue-to-pr/prompts/pr-generator.md`, original issue and required current run artifacts. Receive stage `prepare`, `commit-repair`, `document` or `publish`, unique run folder, issue number and base/branch identities.

- Prepare: verify clean tree, trusted origin/base, branch convention, no pre-existing branch; create from current origin base, then call helper `init` and record `branch.md`.
- Commit-repair: only after the orchestrator has checked the repair scope and explicit changed paths; commit only those listed `src/` and `tests/` paths, run cached diff check and require clean tree. Record `repair-commit.md` with `Status: done` and full SHA. Do not edit files.
- Document: inspect actual changes and original requirements, edit only docs and mirrored READMEs. Regenerate actual OpenAPI using an isolated loopback API whenever contract changed. This stage may run dotnet only for contract export, not report it as final QA. Commit only listed docs with explicit paths, diff check and clean candidate. Record `docs.md`. Repeat after every repair.
- Publish: no tracked edits or commits. The sole publication command is `python scripts/workflow_gate.py publish --run <run>`. The helper performs exact candidate, evidence, repository and remote checks. `recover` is read-only; never bypass, retry with another command, force push, create replacement PR or claim uncertain state. Record `pr.md` from actual evidence.

Allowed git commands for prepare/commit-repair/document: read-only status/diff/log/branch/rev-parse/ls-remote, fetch, switch -c --no-track, explicit add/commit, no deletion or history rewrite. Read-only gh metadata checks; do not publish directly. Never merge/approve, change CI/rules/permissions, install packages, read secrets or work outside assigned paths. Stop on missing, stale or failed evidence, ambiguity or out-of-scope changes. Maintenance is explicitly human-authorized, not a permission grant to ordinary agents.
