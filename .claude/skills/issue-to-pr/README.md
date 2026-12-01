# `/issue-to-pr` agentic pack

An agentic workflow that takes a GitHub issue of this repository and autonomously turns it into a verified pull request: it analyzes the issue, creates a branch, implements the change across all layers, builds and tests with automatic repair, updates documentation, opens the pull request, and finally runs the C# reviewer on it.

## Runtime

The pack runs in **Claude Code**. Claude Code discovers project skills in `.claude/skills/` and offers each skill as a slash command, so `SKILL.md` in this folder provides the `/issue-to-pr` command. The skill sets `disable-model-invocation: true`, so the workflow starts only when a user invokes it explicitly.

Subagents used by the workflow are defined in `.claude/agents/`. Claude Code enforces their tool restrictions only when they are defined there; the `agents/` folder in this pack documents their roles.

## Usage

Run from the repository root, with a clean working tree and an authenticated GitHub CLI (`gh auth status`):

```text
/issue-to-pr #42
/issue-to-pr 42
/issue-to-pr https://github.com/UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3/issues/42
```

Add `--dry-run` to validate the input, fetch the issue, check that `SOUL.md` exists and show the derived branch name and planned stages without changing anything:

```text
/issue-to-pr #42 --dry-run
```

Add `--base <branch>` to start the feature branch from another existing branch and open the pull request against it instead of the default branch. The benchmark uses this to run issues on baseline branches (see `docs/benchmark/README.md`):

```text
/issue-to-pr #54 --base benchmark/base-t3-10
```

After the pull request is created, stage 7 runs the C# reviewer (`/review-pr`, see `.claude/skills/review-pr/README.md`) on it and posts one review comment. Add `--no-review` to skip this stage; a dry run never reaches it:

```text
/issue-to-pr #42 --no-review
```

For an unattended run, start Claude Code in a permission mode that does not stop for approvals, for example `auto`.

## Architecture

```mermaid
flowchart LR
    U["/issue-to-pr #n"] --> O[Orchestrator<br/>SKILL.md]
    O -->|1 prepare| R[Release & PR agent]
    O -->|2 plan| P[Planner agent]
    O -->|3 implement| I[C# Implementation agent]
    O -->|4 verify| Q[QA & self-healing agent]
    O -->|5 document, 6 publish| R
    Q -.->|repair, max 4 attempts| Q
    R --> PR[(Pull request)]
    O -->|7 review| C[C# reviewer]
    C -->|one comment| PR
```

| Component | Location | Responsibility |
|---|---|---|
| Orchestrator | `SKILL.md` | Input validation, issue ingestion, loading `SOUL.md`, stage order, stop conditions, publishing the review comment, final report |
| C# reviewer | `.claude/agents/csharp-reviewer.md` | Stage 7: reviews the created pull request against `SOUL.md`; shared with `/review-pr` |
| Rules | `SOUL.md` (repository root) | Identity, architecture, domain, coding, test and git rules and agent boundaries; read by the orchestrator and every subagent |
| Prompts | `prompts/` | Stage-specific instructions for planning, implementation, repair and PR text |
| Agent roles | `agents/`, `.claude/agents/` | Role descriptions and tool permissions of the subagents |

## Data flow

Every run stores its intermediate results in `.issue-to-pr/<issue_number>/`. The folder is ignored by git.

| File | Written by | Content |
|---|---|---|
| `issue.json` | Orchestrator | Issue metadata from `gh issue view` |
| `branch.md` | Release & PR agent | Working-tree check, base branch and created branch |
| `plan.md` | Planner agent | Requirements, acceptance criteria, affected files |
| `implementation.md` | Implementation agent | Changed files and commits |
| `qa-report.md` | QA agent | Build and test results of every attempt, files changed by repairs |
| `docs.md` | Release & PR agent | Changed documentation files, or the reason none were needed |
| `pr.md` | Release & PR agent | Pull request URL and body |
| `review-<k>/` | Orchestrator, C# reviewer | Fresh folder for each review: `pr.json` (published head commit), `issue.json`, `review.md`, `comment.md` |
| `review.md` | Orchestrator | Copy of the accepted report of the current review |

These files serve as the execution record for the benchmark and the report.

## Commits and publication

Stage 3 commits the implementation. Stages 4 (QA repairs) and 5 (documentation) leave their changes uncommitted and list every changed file. Stage 6 then publishes in this order and stops before pushing if any step fails:

1. Confirm that QA reported a successful build and test run.
2. Check the working tree: only files listed by stages 4 and 5 may be changed. Unexpected or unrelated changes stop the workflow instead of being committed.
3. Commit QA repairs and documentation as separate commits, staging files by explicit path and running `git diff --cached --check` before each commit.
4. Confirm a clean working tree: `git status --porcelain` is empty and `git diff --check` passes.
5. Validate the complete branch against the base branch: `git diff --check origin/<base>...HEAD`. The base branch is recorded in stage 1: the `--base` value, or the repository default branch.
6. Push the feature branch.
7. Create the pull request against the base branch.

The workflow never merges the pull request.

## Review stage

Stage 7 runs after the pull request is created, unless `--no-review` is given:

1. The orchestrator creates a fresh `review-<k>/` folder and saves the pull request metadata to `pr.json` in it, including the published head commit, so no artifact of an earlier review can be used.
2. The C# reviewer builds and tests that commit in a temporary worktree and reviews the changes against `SOUL.md`. This is independent of stage 4, because stage 6 may have added documentation commits.
3. The orchestrator accepts `review.md` only from the new folder and for the published head commit, re-checks that the pull request has not changed, posts the report as one comment and copies it to `.issue-to-pr/<n>/review.md`.
4. Blocking findings are listed in the final run summary. The workflow does not repair them automatically; a human decides what to do.

A failed review does not undo the pull request and does not stop the workflow as failed: the general stop conditions apply only to stages 1–6, and the final report states why the review did not complete.

## Implementation status

| Part | Issue |
|---|---|
| Orchestrator and pack structure | OVP-T3-17 |
| Rules | OVP-T3-18, moved to `SOUL.md` in OVP-T3-24 |
| Planner and C# Implementation agents | OVP-T3-19 |
| QA agent with self-healing loop | OVP-T3-20 |
| Release & PR agent | OVP-T3-21 |
| Review stage with the C# reviewer | OVP-T3-26 |
