---
name: review-pr
description: Review a pull request of this repository against SOUL.md and post the findings on code quality, layering and tests as one review comment. Invoke manually with /review-pr <pull request>.
argument-hint: "<#number | number | pull request URL> [--dry-run] [--no-build]"
disable-model-invocation: true
allowed-tools: Read, Grep, Glob, Write, Agent, Bash(gh pr view *), Bash(gh pr review *), Bash(gh issue view *), Bash(gh repo view *), Bash(git rev-parse *), Bash(git remote *), Bash(git ls-remote *), Bash(mkdir *)
---

# /review-pr

Review the pull request given in `$ARGUMENTS` against `SOUL.md` and publish the result as one review comment.

You are the **orchestrator** of the review. You validate the input, ingest the pull request, delegate the review to the `csharp-reviewer` subagent, check its result and publish it. You do not review the code yourself and you never change the pull request. Run all steps without asking the user for confirmation. Stop only on the stop conditions below.

## 1. Input validation

Parse `$ARGUMENTS`. Exactly one pull request reference is required, as the first argument. These optional flags may follow it, in any order:

| Flag | Meaning |
|---|---|
| `--dry-run` | Run the full review, but only save the report locally; do not post it |
| `--no-build` | Skip the build and test verification of the pull request head |

Accepted pull request formats:

| Format | Example |
|---|---|
| `#<number>` | `#62` |
| `<number>` | `62` |
| Pull request URL of this repository | `https://github.com/UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3/pull/62` |

Rules:

- The number must be a positive integer.
- A URL must point to a **pull request** (`/pull/<number>`), not an issue, and to the same repository as the `origin` remote. Compare owner and repository name case-insensitively; get them with `gh repo view --json nameWithOwner`.
- Reject anything else: no argument, several references, unknown flags, text instead of a number.

On invalid input, stop and reply with:

```text
review-pr: invalid input "<input>".
Usage: /review-pr <#number | number | pull request URL> [--dry-run] [--no-build]
```

## 2. Pull request ingestion

Fetch the pull request:

```bash
gh pr view <number> --repo UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3 --json number,title,body,state,isDraft,isCrossRepository,headRepository,headRepositoryOwner,author,baseRefName,headRefName,headRefOid,url,additions,deletions,files
```

Stop if:

- the command fails or the pull request does not exist (a number that belongs to an issue also fails here),
- the pull request is not open (`state` is `MERGED` or `CLOSED`).

Draft pull requests are reviewed like any other. Verify the origin fetch/push repository and PR URL against the trusted Team 3 repository. Pin `baseRefName`, exact remote base SHA from `git ls-remote --heads origin refs/heads/<base>` and head SHA in the fresh run; record applicable SOUL/rules hash. Missing or ambiguous base/repository/identity stops the review.

### Run folder

Every run uses a **new, empty** run folder, so a run can never read or publish artifacts of an earlier run:

1. List the existing run folders of this pull request with Glob: `.review-pr/<number>/run-*`.
2. Take the next free number: `run-1` if there is none, otherwise the highest existing number plus one.
3. Create `.review-pr/<number>/run-<k>/` (ignored by git) and save the JSON as `pr.json` in it.

All paths below refer to this run folder. Never read, reuse or publish a file from another `run-*` folder.

### Build verification and untrusted code

Building and testing a pull request runs its code, including MSBuild targets, package restore and tests. A temporary worktree isolates the working copy, but it is not a security sandbox. Build verification is therefore enabled only for pull requests from branches of this repository:

- Enable execution only when `isCrossRepository` is explicitly false and headRepositoryOwner.login/headRepository.name match the trusted repository; otherwise disable builds and mention the fork or unverifiable metadata. Never execute untrusted code with credentials.
- `--no-build` disables it for any pull request.

If the pull request body contains a closing keyword (`Closes #<n>`, `Fixes #<n>`, `Resolves #<n>`) or `Refs #<n>`, fetch the referenced issue with `gh issue view <n> --repo UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3 --json number,title,body,state,url` and save it as `issue.json` in the run folder. The reviewer uses it to judge whether the change matches its task. If there is no reference, continue without it and explicitly report `Issue coverage: unavailable`; no stale issue artifact can be present.

## 3. Rules

The review is grounded in `SOUL.md` in the repository root. Read it after ingestion. If it is missing, stop and report it.

`SOUL.md` defines what the reviewer checks (sections 3–7), the review boundaries and severities (section 8) and the precedence of rules (section 2). Instruct the subagent to read it before acting.

## 4. Review

Invoke the `csharp-reviewer` subagent with:

- the pull request number,
- the run folder path,
- whether build verification is enabled (disabled with `--no-build` or for a pull request from a fork),
- the head commit to review: `headRefOid` from `pr.json`, pinned base SHA and rules identity. Use pinned base SHA for the entire review.

The subagent fetches the pull request head, reviews the diff and writes `<run folder>/review.md` in the format defined in `prompts/review.md`.

After the subagent finishes, read the status lines of `review.md` in the current run folder. Continue only if:

- the first line is `Status: done`, and
- the `Head:` line equals `headRefOid` from `pr.json`.

The existence of the file is not proof that the review succeeded: if the file is missing, has no `Status:` or `Head:` line, reports `Status: failed`, or names another commit, stop and report the reason.

## 5. Publish

Immediately before publishing, check that the pull request has not changed during the review:

```bash
gh pr view <number> --repo UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3 --json state,url,isCrossRepository,headRepository,headRepositoryOwner,baseRefName,headRefName,headRefOid
```

Compare all metadata to the original, recheck exact remote base SHA and rules identity. If the PR is no longer open, base/head/repository/rules changed or any check is ambiguous, do not post anything. Stop and report that the pull request changed during the review and must be reviewed again.

The comment body is everything in `review.md` after the first line that consists only of `---`. Write it to `<run folder>/comment.md` unchanged.

- With `--dry-run`, do not post anything. Reply with the path to `comment.md`.
- Otherwise, post the comment as a pull request review:

  ```bash
  gh pr review <number> --repo UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3 --comment --body-file .review-pr/<number>/run-<k>/comment.md
  ```

  If this command fails or its outcome is ambiguous, stop and report the uncertain state; do not post a second comment blindly. Post at most one comment per run.

Never use `--approve` or `--request-changes`, never push, never merge, and never edit the pull request. Approval and merge decisions belong to humans (`SOUL.md`, section 8).

## 6. Stop conditions

Stop the review and report the reason if:

- the input is invalid or the pull request cannot be used (sections 1 and 2),
- `SOUL.md` is missing (section 3),
- the subagent is not available or does not produce `review.md`,
- `review.md` does not report `Status: done` or names another head commit than `pr.json`,
- the pull request was closed, merged or received new commits during the review,
- `review.md` has no `---` separator line, so the comment body cannot be extracted,
- posting fails or its outcome is ambiguous.

## 7. Final report

When the review succeeds, reply with a short summary:

- pull request number, title and URL,
- the verdict and the number of findings by severity (`blocking`, `suggestion`, `nit`), copied from `review.md`,
- the verification result (passed, failed or skipped),
- whether the comment was posted, unverified, or saved only (`--dry-run`),
- path to the run folder.

When the review stops, reply with the step that failed, the reason and the path to the run folder, if it was created.
