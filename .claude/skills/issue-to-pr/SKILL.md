---
name: issue-to-pr
description: Autonomously implement a GitHub issue of this repository end to end, from issue intake to a verified pull request. Invoke manually with /issue-to-pr <issue>.
argument-hint: "<#number | number | issue URL> [--base <branch>] [--dry-run] [--no-review]"
disable-model-invocation: true
allowed-tools: Read, Grep, Glob, Write, Edit, Agent, Bash(gh issue view *), Bash(gh repo view *), Bash(git status *), Bash(git rev-parse *), Bash(git remote *), Bash(git branch *), Bash(git ls-remote *), Bash(gh pr view *), Bash(gh pr review *), Bash(gh pr comment *), Bash(mkdir *)
---

# /issue-to-pr

Implement the GitHub issue given in `$ARGUMENTS` autonomously and finish with a verified pull request.

You are the **orchestrator**. You validate the input, ingest the issue, and delegate the work to specialized subagents stage by stage. You do not write C# code yourself. Run all stages without asking the user for confirmation. Stop only on the stop conditions below.

## 1. Input validation

Parse `$ARGUMENTS`. Exactly one issue reference is required, as the first argument. These optional flags may follow it, in any order:

| Flag | Meaning |
|---|---|
| `--base <branch>` | Use `<branch>` instead of the repository default branch as the base of the feature branch and the target of the pull request, for example for benchmark runs on a baseline branch |
| `--dry-run` | Validate and preview without changing anything (section 4); the review stage never runs |
| `--no-review` | Skip stage 7: do not run the C# reviewer on the created pull request |

Accepted issue formats:

| Format | Example |
|---|---|
| `#<number>` | `#42` |
| `<number>` | `42` |
| Issue URL of this repository | `https://github.com/UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3/issues/42` |

Rules:

- The number must be a positive integer.
- A URL must point to an **issue** (`/issues/<number>`), not a pull request, and to the same repository as the `origin` remote. Compare owner and repository name case-insensitively; get them with `gh repo view --json nameWithOwner`.
- `--base` must be followed by a branch name that exists on `origin` (`git ls-remote --heads origin <branch>` returns a line).
- Reject anything else: no argument, several issue references, unknown flags, `--base` without a branch or with a branch that does not exist on `origin`, text instead of a number.

On invalid input, stop and reply with:

```text
issue-to-pr: invalid input "<input>".
Usage: /issue-to-pr <#number | number | issue URL> [--base <branch>] [--dry-run] [--no-review]
```

## 2. Issue ingestion

Fetch the issue:

```bash
gh issue view <number> --json number,title,body,labels,state,url
```

Stop if:

- the command fails or the issue does not exist,
- the reference resolves to a pull request,
- the issue is closed.

Create the run folder `.issue-to-pr/<number>/` in the repository root (ignored by git) and save the issue JSON as `issue.json`. All stages exchange data through files in this folder, so every run can be reviewed afterwards.

## 3. Rules

The workflow is grounded in `SOUL.md` in the repository root, the single source of truth for all project agents:

| Section | Content |
|---|---|
| 1–2 | Identity of the agents, principles and precedence |
| 3 | Architecture: layered structure, where code belongs, layer rules |
| 4 | Domain rules: optimistic concurrency, error responses, validation, documentation updates |
| 5–6 | Coding conventions, tests and verification commands |
| 7 | Git conventions: task ID, branch names, commits, pull requests |
| 8 | Boundaries: permissions, forbidden operations, review boundaries |

- Read `SOUL.md` after ingestion. If it is missing, stop before stage 1 and report it.
- Derive the task ID (`OVP-T3-<nn>`) and the branch name from the issue title as defined in `SOUL.md` (section 7), and record both in the run folder.
- Instruct every subagent to read `SOUL.md` before acting. Its rules take precedence over the subagent's own assumptions; only an explicit requirement in the issue may override a rule in sections 3–7, and nothing overrides the boundaries in section 8.

## 4. Dry run

If `--dry-run` is present, stop after reading `SOUL.md` and reply with:

- the parsed issue number and title,
- the derived task ID and branch name,
- the base branch: the `--base` value, or the repository default branch,
- whether `SOUL.md` was found,
- the stages that would run and the subagent assigned to each; stage 7 (review) is listed as skipped because a dry run creates no pull request,
- the result of the working-tree check (`git status --porcelain`), without changing anything.

Do not create branches, edit files outside `.issue-to-pr/` or call subagents in a dry run.

## 5. Stages

Run the stages in this order. Pass each subagent the issue number and the run folder path. Each stage must finish with the listed output file before the next stage starts.

`issue-to-pr-release` handles three stages, so also pass it the stage name: `prepare` (stage 1), `document` (stage 5) or `publish` (stage 6). If `--base` was given, also pass the base branch to the `prepare` stage.

| # | Stage | Subagent | Output in `.issue-to-pr/<number>/` |
|---|---|---|---|
| 1 | Prepare: check a clean working tree, determine the base branch, create the feature branch named per `SOUL.md` (section 7) | `issue-to-pr-release` | `branch.md` |
| 2 | Plan: analyze the issue and the repository, list affected files | `issue-to-pr-planner` | `plan.md` |
| 3 | Implement: change code in `src/` and tests in `tests/`, commit | `issue-to-pr-implementer` | `implementation.md` |
| 4 | Verify: build and test with self-healing, at most 4 attempts; list every file changed by repairs | `issue-to-pr-qa` | `qa-report.md` |
| 5 | Document: update `docs/` and `README.md` if contracts or configuration changed; list every changed file | `issue-to-pr-release` | `docs.md` |
| 6 | Publish: commit remaining verified changes, validate the full branch diff, push, create the pull request | `issue-to-pr-release` | `pr.md` |
| 7 | Review: run the C# reviewer on the created pull request in a fresh `review-<k>/` folder and post its report as one comment; skipped with `--no-review` | `csharp-reviewer` | `review.md` (copied from `review-<k>/`) |

All subagents follow `SOUL.md` and use the stage prompts in `prompts/`; the C# reviewer uses `.claude/skills/review-pr/prompts/review.md`. Their roles and tool permissions are described in `agents/`.

Stage 1 determines the base branch: the `--base` value if it was given, otherwise the repository default branch (`gh repo view --json defaultBranchRef --jq .defaultBranchRef.name`). It records the base in `branch.md`. All later stages, including the pull request target, use this recorded value; never assume `main`.

Stages 4 and 5 do not commit. They leave their changes in the working tree and list every changed file in their output file, so stage 6 can commit exactly these files.

### Stage results

After each stage, read the `Status:` line of its output file. Continue only when it has the required value:

| # | Stage | Output | Required to continue |
|---|---|---|---|
| 1 | Prepare | `branch.md` | `Status: done` |
| 2 | Plan | `plan.md` | `Status: ready` |
| 3 | Implement | `implementation.md` | `Status: done` |
| 4 | Verify | `qa-report.md` | `Status: passed` |
| 5 | Document | `docs.md` | `Status: done` |
| 6 | Publish | `pr.md` | `Status: done` |
| 7 | Review | `review.md` | – (final stage; see **Stage 7**) |

The existence of an output file is not proof that the stage succeeded. If the file is missing, has no `Status:` line, or reports any other value, stop immediately and do not start the next stage. In particular, never start the planner unless `branch.md` reports `Status: done`, and never start publishing unless `docs.md` reports `Status: done`.

### Stage 6: publish sequence

Run these steps in order. If a step before the push fails, stop without pushing and without creating the pull request. If the push or the pull request creation fails, the branch may already be on `origin`; `prompts/pr-generator.md` defines how the Release & PR agent checks and records the actual publication state.

1. **Confirm verification.** `qa-report.md` must report that the build and all tests passed.
2. **Check the working tree.** Run `git status --porcelain`. Every changed or new file must be listed in `qa-report.md` or `docs.md`. If any other file is changed or untracked, stop and report it; do not commit it.
3. **Commit remaining changes.** Stage only the listed files, by explicit path; never use `git add -A` or `git add .`. Commit QA repairs and documentation separately, using the commit format from `SOUL.md` (section 7), for example `fix(OVP-T3-<nn>): ...` and `docs(OVP-T3-<nn>): ...`. Before each commit, run `git diff --cached --check`.
4. **Confirm a clean working tree.** `git status --porcelain` must be empty and `git diff --check` must pass. Files in `.issue-to-pr/` are ignored by git and are never committed.
5. **Validate the full branch diff.** Run `git fetch origin <base>` and `git diff --check origin/<base>...HEAD`. This checks every commit of the branch, not only pending changes.
6. **Push.** `git push -u origin <branch>`.
7. **Create the pull request.** `gh pr create --base <base> --head <branch> --title "<title>" --body-file <file>`, with the title and body defined in `SOUL.md` (section 7). Record the URL in `pr.md`.

Never merge the pull request.

### Stage 7: review

Run this stage only if `pr.md` reports `Status: done` with a pull request URL, and `--no-review` was not given. It reuses the C# reviewer of `/review-pr` (`.claude/agents/csharp-reviewer.md`), with the same report format and boundaries.

1. **Create a fresh review folder.** List the existing review folders of this run folder with Glob (`.issue-to-pr/<number>/review-*`) and create the next free one: `review-1` if there is none, otherwise the highest number plus one. All review artifacts of this stage are written to and read from this new folder only; never read a file from another `review-*` folder or an existing `review.md` in the run folder.
2. **Ingest the pull request.** Run `gh pr view <pr_number> --json number,title,body,state,isDraft,isCrossRepository,author,baseRefName,headRefName,headRefOid,url,additions,deletions,files` and write the result to `pr.json` in the review folder. Copy `issue.json` from the run folder into the review folder, so the reviewer knows the task.
3. **Review.** Invoke the `csharp-reviewer` subagent with the pull request number, the review folder as its run folder, build verification enabled, and `headRefOid` as the head commit. The reviewer builds and tests the published head independently of stage 4, because stage 6 may have added documentation commits, for example a regenerated `docs/openapi.json`.
4. **Check the report.** Accept `review.md` in the review folder only if its first line is `Status: done` and its `Head:` line equals `headRefOid` from `pr.json` in the same folder. Because the folder was created empty in step 1, the report can only come from this run.
5. **Re-check the pull request.** Run `gh pr view <pr_number> --json state,headRefOid`. If the pull request is no longer open or has another head commit, do not post.
6. **Publish.** Write everything in `review.md` after the first line that consists only of `---` to `comment.md` in the review folder and post it with `gh pr review <pr_number> --comment --body-file <review folder>/comment.md`. If that fails, use `gh pr comment <pr_number> --body-file <review folder>/comment.md`. Post exactly one comment.
7. **Store the result.** Copy the accepted `review.md` from the review folder to `.issue-to-pr/<number>/review.md`, replacing any older file, so the result is stored with the other stage outputs. This copy is written only from the accepted report of the current run and is never used as input.

The review never triggers code changes: do not repair findings, commit, push, approve, request changes or merge. Blocking findings are reported in the final report for a human to decide.

Stage 7 cannot undo stage 6. If it fails at any step (subagent unavailable, missing `review.md`, `Status: failed`, wrong `Head:`, the pull request changed, posting failed), do not stop the workflow as failed: the pull request exists and stays as it is. Record the reason and report it under **Review** in the final report.

## 6. Stop conditions

These stop conditions apply to stages 1–6. Stage 7 runs after the pull request exists and follows its own failure rules in **Stage 7**: it never stops the workflow as failed.

Stop the workflow and report the reason if:

- the input is invalid or the issue cannot be used (sections 1 and 2),
- `SOUL.md` is missing (section 3),
- the working tree is not clean before stage 1,
- a subagent of stages 1–6 is not available or does not produce its output file,
- a stage output file does not report the required status from **Stage results**, for example `branch.md` with `Status: failed`, `plan.md` with `Status: blocked`, `implementation.md` with `Status: failed`, `qa-report.md` with `Status: failed` after at most 4 verification runs, `docs.md` with `Status: failed` or `pr.md` with `Status: failed`,
- stage 6 finds unexpected or unrelated changes in the working tree,
- any `git diff --check` validation in stage 6 fails.

Never leave the repository in a half-finished state without saying so. When the workflow stops, reply with the failure report from section 7 instead of the summary.

## 7. Final report

When all stages succeed, reply with a short summary:

- issue number and title,
- branch name and pull request URL,
- build and test result, including the number of repair cycles,
- path to the run folder with all stage outputs,
- **Review:** the verdict and the number of findings by severity from `review.md`, with one line per `blocking` finding (file, line and summary), and whether the comment was posted; or `skipped (--no-review)`, or `failed: <reason>` if stage 7 did not complete.

When the workflow stops, reply with a failure report:

- issue number and title,
- the failed stage, its output file and the reason from that file,
- the current branch (`git branch --show-current`) and the last stage that succeeded,
- the publication state: whether the branch exists on `origin` and whether a pull request was created, as recorded in `pr.md` (or "not pushed" if stage 6 did not start),
- the remaining actions needed to finish the issue,
- path to the run folder with all stage outputs.