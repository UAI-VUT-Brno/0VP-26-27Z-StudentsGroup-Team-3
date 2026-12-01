---
name: review-pr
description: Review a pull request of this repository against SOUL.md and post the findings on code quality, layering and tests as one review comment. Invoke manually with /review-pr <pull request>.
argument-hint: "<#number | number | pull request URL> [--dry-run] [--no-build]"
disable-model-invocation: true
allowed-tools: Read, Grep, Glob, Write, Agent, Bash(gh pr view *), Bash(gh pr review *), Bash(gh pr comment *), Bash(gh issue view *), Bash(gh repo view *), Bash(git rev-parse *), Bash(mkdir *)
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
gh pr view <number> --json number,title,body,state,isDraft,author,baseRefName,headRefName,headRefOid,url,additions,deletions,files
```

Stop if:

- the command fails or the pull request does not exist (a number that belongs to an issue also fails here),
- the pull request is not open (`state` is `MERGED` or `CLOSED`).

Draft pull requests are reviewed like any other.

Create the run folder `.review-pr/<number>/` in the repository root (ignored by git) and save the JSON as `pr.json`.

If the pull request body contains a closing keyword (`Closes #<n>`, `Fixes #<n>`, `Resolves #<n>`) or `Refs #<n>`, fetch the referenced issue with `gh issue view <n> --json number,title,body,state,url` and save it as `issue.json`. The reviewer uses it to judge whether the change matches its task. If there is no reference, continue without it.

## 3. Rules

The review is grounded in `SOUL.md` in the repository root. Read it after ingestion. If it is missing, stop and report it.

`SOUL.md` defines what the reviewer checks (sections 3–7), the review boundaries and severities (section 8) and the precedence of rules (section 2). Instruct the subagent to read it before acting.

## 4. Review

Invoke the `csharp-reviewer` subagent with:

- the pull request number,
- the run folder path,
- whether build verification is enabled (disabled with `--no-build`).

The subagent fetches the pull request head, reviews the diff and writes `<run folder>/review.md` in the format defined in `prompts/review.md`.

After the subagent finishes, read the first line of `review.md`. Continue only if it is `Status: done`. The existence of the file is not proof that the review succeeded: if the file is missing, has no `Status:` line, or reports `Status: failed`, stop and report the reason from the file.

## 5. Publish

The comment body is everything in `review.md` after the first line that consists only of `---`. Write it to `<run folder>/comment.md` unchanged.

- With `--dry-run`, do not post anything. Reply with the path to `comment.md`.
- Otherwise, post the comment as a pull request review:

  ```bash
  gh pr review <number> --comment --body-file .review-pr/<number>/comment.md
  ```

  If this command fails, post the same file as a regular pull request comment with `gh pr comment <number> --body-file .review-pr/<number>/comment.md` and mention the fallback in the final report. Post exactly one comment per run.

Never use `--approve` or `--request-changes`, never push, never merge, and never edit the pull request. Approval and merge decisions belong to humans (`SOUL.md`, section 8).

## 6. Stop conditions

Stop the review and report the reason if:

- the input is invalid or the pull request cannot be used (sections 1 and 2),
- `SOUL.md` is missing (section 3),
- the subagent is not available or does not produce `review.md`,
- `review.md` does not report `Status: done`,
- `review.md` has no `---` separator line, so the comment body cannot be extracted,
- both posting commands fail.

## 7. Final report

When the review succeeds, reply with a short summary:

- pull request number, title and URL,
- the verdict and the number of findings by severity (`blocking`, `suggestion`, `nit`), copied from `review.md`,
- the verification result (passed, failed or skipped),
- whether the comment was posted, posted as a fallback comment, or saved only (`--dry-run`),
- path to the run folder.

When the review stops, reply with the step that failed, the reason and the path to the run folder, if it was created.
