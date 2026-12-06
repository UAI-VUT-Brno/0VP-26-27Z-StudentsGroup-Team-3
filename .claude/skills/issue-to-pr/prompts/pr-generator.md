# Release and pull request prompt

Run only the explicitly assigned stage: prepare, commit-repair, document/candidate, or publish. Read SOUL.md, original issue and fresh run artifacts. Never edit workflow rules, gate or CI in an ordinary run.

## Stage 1: prepare

1. **Check the working tree.** `git status --porcelain` must be empty. Files in `.issue-to-pr/` are ignored by git and do not count. If anything is listed, stop with `Status: failed` and list the files.
2. **Determine the base branch.** If the orchestrator passed a base branch (from `--base`), use it and confirm that it exists on `origin` with `git ls-remote --heads origin <base>`; if it does not, stop with `Status: failed`. Otherwise use the repository default branch: `gh repo view --json defaultBranchRef --jq .defaultBranchRef.name`. Never assume `main`.
3. **Derive the task ID and branch name** from the issue title as defined in `SOUL.md` (section 7). If the orchestrator already passed them, use the passed values. Choose the branch type from the issue: `feat` for new functionality, `fix` for bugs, `test` for test-only work, `docs` for documentation-only work.
4. **Check that the branch does not exist** locally (`git rev-parse --verify --quiet refs/heads/<branch>`) or on `origin` (`git ls-remote --heads origin <branch>`). If it exists, stop with `Status: failed`.
5. **Create the branch from the up-to-date base:**

   ```bash
   git fetch origin <base>
   git switch -c <branch> --no-track origin/<base>
   ```

   `--no-track` keeps the new branch from tracking the base branch, so a plain `git push` can never target the base. The publication helper later pushes the verified immutable SHA, not a mutable branch reference.

6. Run `python scripts/workflow_gate.py init --run <run> --base <base> --branch <branch>`; it checks the exact clean base, original issue and trusted origin and writes the immutable manifest. Stop if it fails. Write `branch.md`:

```markdown
# Branch: #<issue number> <issue title>

Status: done | failed
Task ID: OVP-T3-<nn>
Base branch: <base>
Branch: <branch>
Created from: origin/<base> at <short commit hash>
Working tree before start: clean | <list of files>
```

## Repair commit (before stage 5)

Only when explicitly invoked by the orchestrator after a successful `repair` scope check. Compare the repair report's exact paths against staged, unstaged and untracked changes; only `src/` and `tests/` are allowed. Stage explicit paths, run `git diff --cached --check`, commit using SOUL section 7, and require clean tree. Write `repair-commit.md` with `Status: done | failed`, changed paths and full commit SHA. Never edit files during this mode. The orchestrator rechecks scope from the original repair checkpoint before starting documentation.

## Stage 5: documentation and candidate commit

Read original `issue.json`, manifest, plan, implementation and any failed-attempt QA repair report. Review the actual full diff from the pinned base SHA, including separately committed repairs; independently identify every contract/documentation change. Require a clean working tree at entry; reject unexpected changed/untracked files. Edit only `docs/`, `README.md`, `README.cs.md`. If REST/DTO contract changed, generate the actual runtime `docs/openapi.json` using the existing export procedure in `docs/OpenAPI.md`, not a hand-edited prediction. Build/start an isolated loopback API for export, using LoadTest with `Swagger:Enabled=true` and `Mcp:Enabled=false` (or Development with explicitly isolated temp storage); use a free port, verify the correct process, stop it afterward. The export build is not final QA. If export or environment fails, stop. Do not use shared real data. Update other affected docs, preserving historical evidence and mirrored Czech/English README content.

Commit only listed documentation paths, using explicit `git add <paths>` and `git diff --cached --check`; never stage unknown files. Validate full branch diff against pinned base and require clean working tree. Write `docs.md` with `Status: done | failed`, actual changes, export method/result (or evidence why no contract changed), `Candidate: <full SHA>` on its own line and explicit file list. The next stage verifies this exact clean commit. Repeat this stage after *every* repair before final QA. No commit or source/documentation edit after final gate.

## Stage 8: publish

Read original issue, manifest, current candidate, verification and independent coverage/review artifacts. The owner must have explicitly invoked the publication-capable workflow. Write `pr-body.md` from actual machine-generated evidence and the full diff, including `Closes #<issue number>`, exact candidate SHA, Release/restore audit results, actual TRX counts, warnings and independent review result. No claims unsupported by current evidence. Do not edit tracked files or commit. Run only:

```sh
python scripts/workflow_gate.py publish --run <run>
```

The helper is the required automated gate and publication path: validates clean candidate and all evidence, checks repository/base/head/issue/state and pushes the exact immutable SHA. No direct push, `gh pr create`, force, bypass or alternative retry. If it fails, do not publish or edit anything. Use read-only `python scripts/workflow_gate.py recover --run <run>` if the remote state is uncertain; if that also fails, report unverified. Never assume a branch was not pushed after a failed command. No auto merge/approval.

Write `pr.md` with `Status: done | failed`, actual `publication.json` state, trusted repo/base/head and candidate SHA, URL only if verified exact open same-repo PR, commit list, and failed step/reason if applicable. Publication success requires exit 0 and verified remote identity. Preserve original evidence.
