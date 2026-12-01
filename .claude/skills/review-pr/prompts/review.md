# Review prompt

This prompt defines how the C# reviewer reviews one pull request and the exact format of its report. The rules themselves are in `SOUL.md`; this file describes the method.

## 1. Understand the intent

1. Read `pr.json`: title, description, base branch, head commit (`headRefOid`) and the list of changed files.
2. If `issue.json` exists, read the issue. It defines what the pull request is supposed to do. A change that the issue does not ask for is a scope finding; a requirement of the issue that the pull request does not implement is a finding as well.
3. Classify the pull request: production code, tests only, documentation only, or agent configuration (`.claude/`, `SOUL.md`). Checklist areas that do not apply are marked `n/a`.

## 2. Get the changes

Fetch the base branch and the pull request head without touching the main working tree:

```bash
git fetch origin <base>
git fetch origin pull/<number>/head
git rev-parse FETCH_HEAD
```

The result must equal `headRefOid` from `pr.json`. If it differs, the pull request changed after ingestion: review the fetched commit and record both values in the report. Use this commit as `<sha>` below.

- Changed files: `git diff --stat origin/<base>...<sha>`
- Changes of one file: `git diff origin/<base>...<sha> -- <path>`
- Full content of a file at the head: `git show <sha>:<path>`
- Whitespace problems in the whole change: `git diff --check origin/<base>...<sha>`

Always read the full file at the head for every changed C# file, not only the diff hunks. Many problems, such as a missing test or a wrong layer, are visible only in context. Use Grep and Read on the main working tree only for unchanged files that the pull request depends on.

## 3. Verify (unless disabled)

Build and test the pull request head in a separate worktree:

```bash
git worktree add --detach <run folder>/worktree <sha>
dotnet build <run folder>/worktree/UAI.ZeroVP.sln --configuration Release
dotnet test <run folder>/worktree/UAI.ZeroVP.sln --configuration Release --no-build
git worktree remove --force <run folder>/worktree
git worktree prune
```

- Record the build result, the warnings located in changed files, and the test totals (passed, failed, skipped).
- A failed build, a failing test or a new warning in a changed file is a `blocking` finding. Name the failing test or the warning code and file.
- Always remove the worktree, also when the build or tests fail. If removal fails, mention it in the report.
- When verification is disabled (`--no-build`), write `Verification: skipped` and do not claim anything about build or test results.

## 4. Review checklist

Check every changed file against the following areas. Each area refers to the section of `SOUL.md` that defines the rules.

| Area | `SOUL.md` | What to check |
|---|---|---|
| Scope | 2, 3 | The change matches the pull request description and the issue; no unrelated refactoring, renaming or reformatting; no new NuGet packages or changes to CI, Docker or `.editorconfig` unless the issue asks for them |
| Code quality and conventions | 5 | Readability and naming, duplication, error handling, `async` with `CancellationToken`, file-scoped namespaces, `sealed` types, XML documentation of public members, line wrapping, no trailing whitespace, UTF-8 with BOM for `.cs` files |
| Layering | 3 | Allowed project references (check `.csproj` changes), storage only through `ITodoRepository`, both repository implementations changed together, mapping in `TodoMapper`, no entity in API responses, `TimeProvider` instead of `DateTime.UtcNow`, read-only MCP tools |
| Domain rules | 4 | Optimistic concurrency through `UpdateAsync` and `409` on stale versions, ProblemDetails helpers, `[ProducesResponseType]` and `<response>` comments for every response, DataAnnotations validation with clear messages, normalization in the mapper |
| Tests | 6 | New or changed behavior has at least one success and one failure test, in the right folder, named `Method_Scenario_ExpectedResult`, isolated from developer data; no deleted, skipped or weakened existing tests (look for removed test methods, `Skip =`, relaxed assertions) |
| Documentation | 4 | Public contract changes are reflected in `docs/OpenAPI.md`, `docs/openapi.json` (regenerated; otherwise `OpenApiContractTests` fails), `docs/MCP.md`, `docs/multi-instance.md`, and in both `README.md` and `README.cs.md` |

Also check the git conventions from `SOUL.md` section 7 (branch name, commit messages, pull request title and body). Report deviations as `nit`, because fixing them would require rewriting history.

## 5. Classify findings

Use the severities from `SOUL.md` section 8:

| Severity | Use when | Examples |
|---|---|---|
| `blocking` | A rule in `SOUL.md` is violated, behavior is broken, or required tests are missing | Controller uses a concrete repository class; new endpoint without tests; failing test; stale version not returning 409; contract changed without regenerating `docs/openapi.json` |
| `suggestion` | No rule is violated, but readability, structure or test quality would clearly improve | Duplicated logic that could use an existing helper; a test that asserts only the status code where the body matters |
| `nit` | Cosmetic detail | Comment wording, inconsistent placement of a comment, commit message format |

Rules for findings:

- Every finding names the file, the line at the pull request head, the rule (`SOUL.md` section and rule name) and a concrete fix.
- Determine line numbers from the file at the head (`git show <sha>:<path>`), not from your memory of the diff.
- Report each problem once. If the same problem occurs in several places, list the places in one finding.
- Problems outside the diff may be mentioned under **Notes**, never as findings.
- Do not report personal preferences that contradict existing code, or features the issue did not ask for.
- Do not invent findings to appear thorough. A clean pull request gets a short report with no findings. Report at most 10 findings; if there are more, keep all `blocking` findings and the most important others, and say how many were omitted.

## 6. Output format

Write `<run folder>/review.md` in exactly this structure. The lines above `---` are read by the orchestrator; everything below `---` is posted to the pull request unchanged.

```markdown
Status: done
Verdict: no blocking findings | blocking findings
Findings: blocking <n>, suggestion <n>, nit <n>
Verification: passed | failed | skipped
---
## Automated C# review

**Verdict:** No blocking findings. | **Verdict:** <n> blocking finding(s).

**Reviewed:** <n> files, base `<base>`, head `<short sha>`.
**Verification:** Release build passed, <passed>/<total> tests passed. | Build failed: <reason>. | <failed> of <total> tests failed: <names>. | Skipped (`--no-build`).

### Summary

<2–4 sentences: what the pull request does, whether it matches its issue, and the overall assessment.>

### Findings

1. **blocking** · `src/UAI.ZeroVP.API/Controllers/TodosController.cs:120` · SOUL.md §3 Layer rules
   <What is wrong and why it matters.>
   **Fix:** <concrete change.>

2. **suggestion** · `tests/UAI.ZeroVP.Tests/Controllers/TodosControllerTests.cs:88` · SOUL.md §6 Tests
   <...>
   **Fix:** <...>

<If there are no findings, write: "No findings.">

### Checklist

| Area | Result |
|---|---|
| Scope | ok / <n> finding(s) / n/a |
| Code quality and conventions | ok / <n> finding(s) / n/a |
| Layering | ok / <n> finding(s) / n/a |
| Domain rules | ok / <n> finding(s) / n/a |
| Tests | ok / <n> finding(s) / n/a |
| Documentation | ok / <n> finding(s) / n/a |

### Notes

<Optional: problems outside the diff, uncertainty, a changed head commit, a worktree that could not be removed. Omit the section if empty.>

---
*Generated by the C# reviewer (`/review-pr`) according to `SOUL.md`. The reviewer only comments; approval and merge decisions belong to the team.*
```

If the review cannot be completed (for example the head cannot be fetched), write:

```markdown
Status: failed
Reason: <what failed and why>
```
