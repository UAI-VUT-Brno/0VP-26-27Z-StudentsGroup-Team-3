# `/review-pr` C# reviewer

An automated code reviewer for pull requests of this repository. It reviews the changes of one pull request against `SOUL.md` and posts one review comment with findings on code quality, layering, domain rules, tests and documentation, each with evidence, severity and a proposed fix.

The same reviewer also runs automatically as stage 9 of `/issue-to-pr` (optional post-publication review; stage 7 is mandatory local candidate review) on every pull request the workflow creates (see `.claude/skills/issue-to-pr/README.md`).

The reviewer only comments. It never approves, requests changes, pushes commits or merges; these decisions belong to the team (`SOUL.md`, section 8).

## Runtime

The reviewer runs in **Claude Code**. `SKILL.md` in this folder provides the `/review-pr` command; it sets `disable-model-invocation: true`, so a review starts only when a user invokes it. The review itself is done by the `csharp-reviewer` subagent defined in `.claude/agents/csharp-reviewer.md`. Claude Code enforces its tool list (the reviewer has no Edit tool); the limits on `git` and `gh` commands are defined in its instructions and in `SOUL.md`, section 8.

## Usage

Run from the repository root with an authenticated GitHub CLI (`gh auth status`) and the .NET 10 SDK:

```text
/review-pr #62
/review-pr 62
/review-pr https://github.com/UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3/pull/62
```

Options:

| Option | Effect |
|---|---|
| `--dry-run` | Runs the full review and saves the report to `.review-pr/<n>/run-<k>/comment.md` without posting it |
| `--no-build` | Skips the build and test verification of the pull request head (faster; the report says the verification was skipped) |

```text
/review-pr #62 --dry-run
/review-pr #62 --no-build
```

The main working tree is never changed and never used as a source of code: the reviewer reads all files from the pull request head with `git fetch`, `git show` and `git grep` and builds it in a temporary worktree in the run folder, which it removes afterwards. The working tree therefore does not need to be clean.

## Security

Build verification runs the code of the pull request, including MSBuild targets, package restore and tests. The temporary worktree isolates the working copy, but it is **not a security sandbox**, and the reviewer's limits on `git` and `gh` commands are instructions, not technical restrictions.

- Use build verification only for trusted pull requests, such as branches of this repository created by the team.
- Pull requests from forks are reviewed without build verification automatically.
- For any other pull request you do not trust, use `--no-build`, or run the review in an isolated environment (for example a disposable virtual machine or container).

## Architecture

```mermaid
flowchart LR
    U["/review-pr #n"] --> O[Orchestrator<br/>SKILL.md]
    O -->|pr.json, issue.json| R[C# reviewer<br/>csharp-reviewer]
    S[(SOUL.md)] --> R
    R -->|review.md| O
    O -->|comment.md| PR[(Pull request comment)]
```

| Component | Location | Responsibility |
|---|---|---|
| Orchestrator | `SKILL.md` | Input validation, pull request and issue ingestion, loading `SOUL.md`, result check, posting the comment, stop conditions, final report |
| C# reviewer | `.claude/agents/csharp-reviewer.md` | Fetches the pull request head, verifies it, reviews the changes and writes the report; read-only for the pull request |
| Review prompt | `prompts/review.md` | Review method, checklist, severity rules and the exact report format |
| Rules | `SOUL.md` (repository root) | Rules the changes are checked against, review boundaries and severities |

Every run creates a new, empty folder `.review-pr/<n>/run-<k>/` (ignored by git), so a run never reads or publishes artifacts of an earlier run:

| File | Content |
|---|---|
| `pr.json` | The pull request as returned by `gh pr view` |
| `issue.json` | The issue referenced in the pull request body, if any |
| `review.md` | Status lines for the orchestrator (status, reviewed head commit, verdict) and the report |
| `comment.md` | The report as posted to the pull request |

## Review checklist

| Area | `SOUL.md` | Examples of what is checked |
|---|---|---|
| Scope | 2, 3 | The change matches the pull request and its issue; no unrelated changes, new packages or CI changes |
| Code quality and conventions | 5 | Naming, duplication, error handling, `async` and `CancellationToken`, XML documentation, `.editorconfig` |
| Layering | 3 | Project references, storage only through `ITodoRepository`, mapping in `TodoMapper`, `TimeProvider` |
| Domain rules | 4 | Optimistic concurrency and `409`, ProblemDetails, `[ProducesResponseType]`, validation |
| Tests | 6 | Success and failure tests for new behavior, test location and naming, no weakened tests |
| Documentation | 4 | Files from the "Public contract changes" table in `SOUL.md`, `docs/openapi.json`, both READMEs |

Git conventions (`SOUL.md`, section 7) are reported as `nit`, because fixing them would require rewriting history.

## Severities

| Severity | Meaning |
|---|---|
| `blocking` | Violates a rule in `SOUL.md`, breaks behavior (including a failing build or test) or lacks required tests |
| `suggestion` | Improves readability, structure or test quality; no rule is violated |
| `nit` | Cosmetic detail |

Every finding names the file and line at the pull request head, the rule and a concrete fix. A clean pull request receives a short report without invented findings.

## Report format

```markdown
## Automated C# review

**Verdict:** 1 blocking finding(s).

**Reviewed:** 3 files, base `main`, head `1a2b3c4`.
**Verification:** Release build passed, 162/162 tests passed.

### Summary

Adds a priority filter to GET /api/todos as requested in #42. The filter works, but the new behavior has no failure test.

### Findings

1. **blocking** · `src/UAI.ZeroVP.API/Controllers/TodosController.cs:61` · SOUL.md §6 Tests
   The new `priority` filter has a success test only; an invalid value is not covered.
   **Fix:** add `GetAll_InvalidPriority_ReturnsBadRequest` to `TodosControllerTests`.

### Checklist

| Area | Result |
|---|---|
| Scope | ok |
| Code quality and conventions | ok |
| Layering | ok |
| Domain rules | ok |
| Tests | 1 finding |
| Documentation | ok |
```

The full format is defined in `prompts/review.md`.

## Stop conditions

The review stops with a clear message when:

- the input is not a pull request reference of this repository (`/review-pr abc`, an issue URL, unknown flags),
- the pull request does not exist or is merged or closed,
- `SOUL.md` is missing,
- the reviewer does not produce a report with `Status: done` for the expected head commit,
- the pull request receives new commits, or is closed or merged, during the review; nothing is posted and the review must be run again.

## History

| Part | Issue |
|---|---|
| C# reviewer, `/review-pr` | OVP-T3-25 |
| Review stage in `/issue-to-pr` | OVP-T3-26 |
