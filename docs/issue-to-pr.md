# Autonomous implementation and review of GitHub issues with `/issue-to-pr`

Technical report, workflow description and evaluation, team 3, course 0VP 26/27Z.

## Current workflow (OVP-T3-34)

The current implementation uses the existing five Claude Code subagents and an executable Python 3.10+ standard-library helper, `scripts/workflow_gate.py`. The original issue, rather than a planner paraphrase, defines acceptance. The nine-stage workflow is:

| Stage | Responsibility |
|---|---|
| 1 Prepare | Verify trusted repository and base, create a clean branch and isolated manifest |
| 2 Baseline | Audited restore, Release rebuild, complete TRX and baseline warnings |
| 3 Plan | Map the original issue and explicit acceptance checklist |
| 4 Implement | Scoped application and test changes with explicit commits |
| 5 Document | Finalize docs and regenerate actual OpenAPI when affected; commit candidate |
| 6 Final QA | Verify exact clean SHA, record independent original-criterion coverage |
| 7 Independent review | Separate read-only candidate review and mandatory executable gate |
| 8 Publish | Push only verified SHA and verify open same-repository PR identity |
| 9 Post-PR review | Optional fresh review with identity guard before posting |

Run `/issue-to-pr <issue> [--base <branch>] [--dry-run] [--no-review]` from a clean trusted repository. `--no-review` skips only stage 9. Missing or ambiguous acceptance criteria require human clarification. The standalone `/review-pr` remains available. See the [skill instructions](../.claude/skills/issue-to-pr/README.md) for usage.

### Evidence and failure handling

Every run uses `.issue-to-pr/<issue>/<uuid>/` with original issue, manifest, baseline, fresh verification attempts, candidate pointer, independent coverage and review artifacts, and publication state. The helper validates the base/candidate/rules identities, complete TRX, original acceptance checklist, warnings relative to baseline, evidence hashes and latest attempt. Documentation precedes final QA; any repair is separately scope-checked and committed, followed by documentation and new verification. Four attempts and three repair cycles are the maximum. Blocking findings, incomplete evidence or changed identity prevent publication. Recovery is read-only and reports ambiguous remote state rather than attempting an alternative push. Human approval and merge are not automated.

The net-diff policy checks permitted paths at stage boundaries and protects rules, CI, gate scripts and historical evidence from ordinary tasks. It is not a filesystem sandbox or a proof that agent-written semantic evidence is correct. The independent reviewer must evaluate the actual implementation; human review remains necessary. The local PR reviewer does not execute fork or unverifiable head code with developer credentials.

The workflow gate fixture suite is executable offline and in CI:

```sh
python -B -m unittest discover -s scripts -p test_workflow_gate.py -v
```

The fixtures are synthetic and do not establish that the revised Claude Code workflow completed a live issue-to-PR run.

---

## Historical report (before OVP-T3-34)

Sections 1–8 below describe the earlier workflow and actual benchmark/demo observations as recorded before the corrective hardening. Statements about stage order, permissions, implementation without executable code and suggested follow-ups refer to that earlier version, not the current workflow above. The original measurements and benchmark restoration references are retained.

## 1. Summary

`/issue-to-pr` is an agentic workflow for the UAI.ZeroVP ToDo REST API (.NET 10). Given a GitHub issue, it creates a feature branch, implements the change across the DTO, Data and API layers, writes xUnit tests, verifies the build and tests with a bounded self-healing loop, updates documentation, opens a pull request with `gh`, and finally runs the C# reviewer on that pull request, which posts one review comment. It runs in Claude Code and consists only of Markdown files: the orchestrator skill, five subagents, stage prompts and the rules in `SOUL.md` in the repository root. It contains no executable code. The C# reviewer can also be run on any pull request with `/review-pr`.

We evaluated the complete workflow, including the reviewer, on two new demo issues (section 5):

- **D1** (an MCP tool filter) ran from the issue to a reviewed pull request in 9 min 40 s without any human intervention. Tests passed on the first verification run, and the reviewer reported no blocking findings.
- **D2** (a REST query filter) stopped in stage 4: the change was correct, but the OpenAPI contract test needs `docs/openapi.json`, which only the later documentation stage may update. After one human instruction the workflow finished the remaining stages, and the reviewer again reported no blocking findings. The run revealed a design gap in the stage order, described in section 5.5.

Earlier, a benchmark against interactive development with GitHub Copilot (section 6) showed similar time to pull request, fewer human interventions and more thorough tests for the agent, with one requirement interpreted too narrowly (section 7.1).

The benchmark protocol and raw data are in [`benchmark/README.md`](benchmark/README.md); the evidence of the demo runs is in [`issue-to-pr/evidence/`](issue-to-pr/evidence/).

## 2. Architecture

### 2.1 Runtime and invocation

The workflow runs in **Claude Code** in `auto` permission mode. Claude Code discovers project skills in `.claude/skills/` and exposes each one as a slash command; subagents are defined in `.claude/agents/`. Both skills set `disable-model-invocation: true`, so they start only when a user types the command:

```text
/issue-to-pr <#number | number | issue URL> [--base <branch>] [--dry-run] [--no-review]
/review-pr <#number | number | pull request URL> [--dry-run] [--no-build]
```

`--dry-run` validates the input, fetches the issue, checks that `SOUL.md` exists and shows the derived branch name and planned stages without changing anything. `--base` runs the workflow on a branch other than `main`; the benchmark used it to work on baseline branches. `--no-review` skips the review stage.

### 2.2 Components

| Component | Location | Responsibility |
|---|---|---|
| Orchestrator | `.claude/skills/issue-to-pr/SKILL.md` | Input validation, issue ingestion, loading `SOUL.md`, stage order, stage result checks, stop conditions, publishing the review comment, final report |
| Planner agent | `.claude/agents/issue-to-pr-planner.md` | Analyzes the issue and the repository and writes a plan |
| C# Implementation agent | `.claude/agents/issue-to-pr-implementer.md` | Implements the plan in `src/` and `tests/` and commits |
| QA & Self-Healing agent | `.claude/agents/issue-to-pr-qa.md` | Builds, tests, diagnoses and repairs failures |
| Release & PR agent | `.claude/agents/issue-to-pr-release.md` | Creates the branch, updates documentation, commits the rest, pushes and opens the pull request |
| C# reviewer | `.claude/agents/csharp-reviewer.md` | Reviews the pull request against `SOUL.md`, builds and tests it in a temporary worktree and writes a structured report; only comments |
| Review skill | `.claude/skills/review-pr/` | `/review-pr` command, review prompt and documentation |
| Prompt library | `.claude/skills/issue-to-pr/prompts/` | Detailed method and output format for each stage |
| Rules | `SOUL.md` (repository root) | Agent identity, architecture, domain, coding, test and git rules and agent boundaries |

The agent configuration has 16 files with about 1,550 lines in `.claude/`, plus `SOUL.md` with about 340 lines.

> **Historical (benchmark, OVP-T3-17 to OVP-T3-23):** the benchmark ran with the six-stage workflow without the reviewer, and with the rules in four files in `.claude/skills/issue-to-pr/rules/` instead of `SOUL.md` (see section 3.1).

### 2.3 Stages and data flow

The orchestrator never writes code itself. It runs seven stages in a fixed order and passes each subagent only the issue number, the run folder and, for the release agent, the stage name.

| # | Stage | Subagent | Output | Required to continue |
|---|---|---|---|---|
| 1 | Prepare: clean working tree, base branch, feature branch | Release | `branch.md` | `Status: done` |
| 2 | Plan | Planner | `plan.md` | `Status: ready` |
| 3 | Implement and commit | Implementer | `implementation.md` | `Status: done` |
| 4 | Verify with self-healing | QA | `qa-report.md` | `Status: passed` |
| 5 | Document | Release | `docs.md` | `Status: done` |
| 6 | Commit the rest, validate, push, create PR | Release | `pr.md` | `Status: done` |
| 7 | Review the pull request and post one comment | C# reviewer | `review-<k>/review.md`, copied to `review.md` | – (final stage; a failure does not undo the PR) |

All stages exchange data only through files in `.issue-to-pr/<issue>/`, which git ignores. This has three effects:

- **Isolation:** each subagent starts with a fresh context and receives only what it needs, not the whole conversation.
- **Traceability:** every run leaves a complete record (issue, plan, implementation report, QA logs, documentation report, pull request body, review), which we used directly as evidence.
- **Explicit gates:** the orchestrator reads the `Status:` line of each output file and stops on any other value. The existence of a file is never treated as success. The review report is additionally accepted only from a fresh review folder and only for the published head commit, and the pull request is checked again before the comment is posted.

### 2.4 Tool permissions

| Subagent | Allowed tools | Additional scope set by instructions |
|---|---|---|
| Planner | Read, Grep, Glob, Write | Writes only `plan.md`; no shell |
| Implementer | Read, Grep, Glob, Edit, Write, Bash, PowerShell | Edits only `src/` and `tests/`; local commits; no build, test or push |
| QA | Read, Grep, Glob, Edit, Write, Bash, PowerShell | Edits only `src/` and `tests/`; `dotnet build` and `dotnet test`; no commits |
| Release | Read, Grep, Glob, Edit, Write, Bash, PowerShell | Edits only `docs/` and the READMEs; git and `gh`; never merges or force-pushes |
| C# reviewer | Read, Grep, Glob, Write, Bash, PowerShell | Writes only its report; read-only git and `gh` commands; builds in a temporary worktree; never comments, approves or merges itself |

Claude Code enforces the tool list of each subagent; the planner, for example, cannot run commands at all, and the reviewer has no Edit tool. Folder and command restrictions are enforced only by the instructions. Stage 6 adds a structural safeguard: it commits only files listed by stages 4 and 5 and stops on any other change.

The implementer is deliberately not allowed to build or test. If it could, it would fix its own errors before handing over, and the first-attempt pass rate could not be measured.

## 3. Prompt engineering

### 3.1 Grounding in repository rules

Generic instructions such as "write clean code" do not tell an agent where code belongs in this repository. `SOUL.md` in the repository root therefore describes the project concretely and points to real files:

- **Sections 1–2:** identity of the agents, their principles and the precedence of rules.
- **Section 3 (architecture):** project dependencies, a table of where each kind of change belongs (with an existing example for each), the rule that both `ITodoRepository` implementations must change together, and documented exceptions such as `TodosController.Repeat()` at the time (removed in OVP-T3-32).
- **Section 4 (domain):** optimistic concurrency, including a table of which operations take a client-supplied `version`, ProblemDetails helpers, validation limits and which documentation to update for each kind of contract change.
- **Sections 5–6 (coding and tests):** `.editorconfig` rules (UTF-8 with BOM for C#), C# conventions, test locations and naming, and the verification commands.
- **Section 7 (git):** branch names, Conventional Commits with the task ID as scope and the pull request template.
- **Section 8 (boundaries):** permissions of each agent, forbidden operations and review boundaries.

The orchestrator and every subagent read `SOUL.md` before acting. If it is missing, the workflow stops.

> **Historical (benchmark, OVP-T3-17 to OVP-T3-23):** until OVP-T3-24, the same rules were split into four files in `.claude/skills/issue-to-pr/rules/` (`architecture.md`, `domain.md`, `code-style.md`, `git-conventions.md`), and every subagent had to read all four before acting; a missing file stopped the workflow. The benchmark runs in section 6 used these four files, so references to them in the benchmark results and evidence describe that state.

### 3.2 Role prompts and stage prompts

Each subagent has a short role definition in `.claude/agents/` (boundaries, inputs, outputs) and a longer stage prompt in `prompts/` (method and output format). Claude Code gives a subagent only its own system prompt, not the main conversation, so every agent definition explicitly lists the files to read first.

### 3.3 Structured outputs

Every stage writes a fixed Markdown template with a `Status:` line. The planner, for example, must number requirements (`R1`, …) and acceptance criteria (`AC1`, …) and map each one to an affected file and a test. Later stages refer to these identifiers, and the final pull request body is filled only from values recorded in the run folder, so the agent cannot report results it has not measured.

### 3.4 Diagnose before repair

The QA prompt requires a written diagnosis for every failure before any edit: what failed (with expected and actual values), the root cause based on code that was read, and the smallest fix. A table of common compiler errors (`CS0246`, `CS1061`, `CS7036`, `CS0535`, …) maps each one to its typical cause in this repository.

### 3.5 Rules against gaming

The prompts explicitly forbid the shortcuts a model may take to make a run look successful:

- deleting, skipping or weakening tests, or catching assertion failures,
- suppressing warnings with `#pragma warning disable` or `<NoWarn>`,
- committing unexpected files (`git add -A` is forbidden; files are staged by explicit path),
- claiming that nothing was published after a push without checking the remote state.

When a new test and the code disagree, the plan decides which side is wrong; existing tests always define existing behavior.

### 3.6 Review prompt

The C# reviewer has its own prompt (`.claude/skills/review-pr/prompts/review.md`): a review method, a checklist mapped to the sections of `SOUL.md` (scope, code quality, layering, domain rules, tests, documentation), the severities `blocking`, `suggestion` and `nit`, and an exact report format. Every finding must name the file and line at the pull request head, the violated rule and a concrete fix, and the prompt forbids inventing findings to appear thorough. The reviewer reads all code from the reviewed commit, never from the local working tree, and builds it in a temporary worktree.

### 3.7 Robustness to the environment

Two details came from observing real runs on a Czech Windows system:

- `dotnet test` printed localized output ("Souhrn testu: celkem…"). The QA agent therefore sets `DOTNET_CLI_UI_LANGUAGE=en` and reads results from TRX files, which do not depend on the console language.
- On Windows, Claude Code uses a PowerShell tool instead of Bash, so the prompts give both variants of each command.

## 4. Failure handling

| Situation | Behavior |
|---|---|
| Invalid input, closed issue, unknown `--base` branch | Stop before any change, with a usage message |
| Missing `SOUL.md` | Stop before stage 1 |
| Dirty working tree or existing branch | Stage 1 fails; nothing is created |
| Ambiguous issue | Planner chooses the least invasive, backward-compatible interpretation and records it under **Assumptions** |
| Unsafe or contradictory issue | Planner returns `Status: blocked`; the workflow stops |
| Compiler error, failing test, new warning | QA repair loop: at most 4 runs in total, so at most 3 repair cycles |
| Same failure after two consecutive repairs | QA stops early, since further attempts are unlikely to help |
| Environment problem (missing SDK, NuGet error, locked file) | QA stops without repairing; code cannot fix it |
| Unexpected file in the working tree before commit | Stage 6 stops without committing it |
| Failure before push | Nothing is published |
| Push or pull request creation fails | Release agent checks the remote state and records whether the branch exists and whether the pull request was created |
| Review fails (stage 7) | The pull request stays as it is; the final report states why the review did not complete. Stage 7 never stops the workflow as failed |
| Pull request changes during the review | The report is not posted; the review must be run again |
| Blocking review finding | Listed in the final report; the workflow does not repair it, a human decides |

The workflow never merges or approves a pull request, pushes to the base branch, force-pushes or deletes branches.

## 5. Demo evaluation of the complete workflow

This section evaluates the current workflow, including the C# reviewer (OVP-T3-25, OVP-T3-26) and `SOUL.md` (OVP-T3-24), on demo issues that the agents had not seen before (OVP-T3-30).

### 5.1 Setup

| ID | Issue | What the change touches | Why it was chosen |
|---|---|---|---|
| D1 | [#80](https://github.com/UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3/issues/80) *Demo: Add a priority filter to the list_todos MCP tool* | MCP tool, MCP tests, `docs/mcp.md`; the REST contract stays unchanged | A complete feature without a REST contract change: tests the full path including stage 7 |
| D2 | [#81](https://github.com/UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3/issues/81) *Demo: Add a priority filter to GET /api/todos* | REST query parameter, `ITodoRepository` and both implementations, tests, `docs/OpenAPI.md`, `docs/openapi.json` | A REST contract change: tests the interaction with `OpenApiContractTests` (OVP-T3-27), which we suspected the stage order could not handle |

- Both issues are labeled `demo`. Their titles have no `OVP-T3-<nn>` task ID, so the agents used the issue number in branch names and commit scopes, as defined in `SOUL.md` section 7.
- Both runs started from `main` at `5ed1c4c` (after OVP-T3-24 to OVP-T3-29) on Windows 11 with PowerShell, .NET 10 SDK and Claude Code 2.1.333 in `auto` permission mode, one after another on the same machine.
- Durations come from the Claude Code output and from the timestamps of the stage output files in the run folders.

### 5.2 Prompts

The only task input is the issue text, fetched by the orchestrator with `gh issue view`. The agents are steered by `SOUL.md`, the agent definitions and the stage prompts described in section 3. The complete human input in both runs:

| Run | Input | When |
|---|---|---|
| D1 | `/issue-to-pr #80` | Start |
| D2 | `/issue-to-pr 81` | Start |
| D2 | `Yes, do steps 1-2 and open the PR.` | After the workflow stopped in stage 4 and proposed two steps: (1) update the documentation including `docs/openapi.json` and verify again, (2) commit, push and open the pull request |

### 5.3 Results

| Metric | D1 | D2 |
|---|---|---|
| Pull request | [#82](https://github.com/UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3/pull/82) | [#83](https://github.com/UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3/pull/83) |
| Total time | 9 min 40 s | 11 min 56 s until the stop, 6 min 11 s after the instruction; about 20 min elapsed, including about 2 min waiting for the human |
| Time to pull request | 7 min 32 s | 18 min 12 s (including the stop) |
| Human interventions | 0 | 1 prompt; no code or file edited by a human |
| First verification run passed | Yes | No |
| Verification runs / repair cycles | 1 / 0 | 3 / 1 |
| Final test result | 171 / 171 (15 new test cases) | 168 / 168 (12 new test cases) |
| Build warnings | 0 | 0 |
| Files changed | 3 | 14 |
| Commits | 3 (`feat`, `test`, `docs`) | 4 (`feat`, `test`, `fix`, `docs`) |
| Review verdict | No blocking findings, 1 suggestion | No blocking findings, 1 suggestion |
| Reviewer's own verification | Release build, 171 / 171 | Release build, 168 / 168 |

Stage durations:

| Stage | D1 | D2 |
|---|---|---|
| 1 Prepare | 0:23 | 0:28 |
| 2 Plan | 1:46 | 3:55 |
| 3 Implement | 1:22 | 3:33 |
| 4 Verify | 1:13 | 2:29, failed; after the instruction about 1:20 for the third run |
| 5 Document | 0:54 | 1:32 |
| 6 Publish | 0:53 | 0:56 |
| 7 Review | 1:14 | 1:25 |

### 5.4 Course of the runs

**D1** ran through all seven stages without interruption.

- **Plan:** the planner made three decisions and recorded each as an assumption. It used a `string` argument instead of the `TodoPriority` enum, because the MCP SDK would reject unknown enum values with its own error instead of the required `INVALID_ARGUMENT`. It filtered in the tool, so the repository and the REST contract stay unchanged. And it changed the existing schema test `Discovery_ListTodosSchemaHasOnlyOptionalFilters`, justified by the issue, which explicitly adds a new argument.
- **Implementation and verification:** two commits, the build and all tests passed on the first run.
- **Documentation and publication:** only `docs/mcp.md`, correctly, because the REST API did not change. Then push and pull request.
- **Review:** no blocking findings. One suggestion: the value is trimmed, but no test sends a padded value such as `" High "`.

**D2** stopped in stage 4 and needed one instruction to finish.

- **Plan:** the planner extended `ITodoRepository.GetAllAsync` with a `priority` parameter in both implementations, as `SOUL.md` requires. Under **Risks**, it predicted that `OpenApiContractTests` would fail in stage 4, because only stage 5 may update `docs/openapi.json`. It listed the exact three changes of the specification.
- **Verification, run 1:** 165 of 168 tests passed. Besides the expected contract test, a new test failed: it expected `application/problem+json`, but the controller's class-level `[Produces("application/json")]` returns `application/json` for all responses, including errors. QA diagnosed the root cause, changed the new test to the actual media type and documented why changing the shared attribute would be out of scope. The same situation occurred in benchmark B1 (section 7.1).
- **Verification, run 2:** 167 of 168. Only the contract test failed. QA stopped without weakening it, the orchestrator stopped the workflow before anything was pushed and reported the exact difference of the specification together with two ways to continue.
- **After the instruction:** the orchestrator kept the agent roles. The release agent updated the documentation and applied the three recorded changes to `docs/openapi.json` by hand, because it does not run `dotnet`. QA verified again with 168 of 168, including the contract test, which proves that the edited file matches the generated specification. Then publication and review followed. The first QA report was kept as `qa-report-run1-failed.md`.
- **Review:** no blocking findings. One suggestion: the JSON repository tests do not cover combining `priority` with the other filters, which the in-memory tests do.

### 5.5 Evaluation

**What worked**

- **Autonomy end to end.** D1 went from the issue to a reviewed pull request with one command. This also verified the end-to-end criterion of OVP-T3-26.
- **Grounded plans.** Both plans chose solutions that fit the repository (the `string` argument and an unchanged repository in D1, both repository implementations changed together in D2) and recorded every decision as an assumption or risk.
- **Rules held under pressure.** QA did not weaken the failing contract test, nothing was pushed after the failure, commits contain no trailers, and the orchestrator did not bend the agent boundaries even after the human instruction.
- **Useful reviews.** Both reviews built and tested the published commit independently, referenced concrete files and lines, and invented no blocking findings. We checked both suggestions in our manual review and both are valid. The reviewer also correctly treated the historical verification records in `docs/mcp.md` as out of scope instead of reporting them.

**What failed**

- **Stage order versus documentation-dependent tests (D2).** Any issue that changes the REST contract fails in stage 4, because `OpenApiContractTests` (added in OVP-T3-27, after the workflow was designed) needs the updated `docs/openapi.json`, but QA may not edit `docs/` and the documentation stage runs later. The agents detected and reported the problem correctly, but the workflow cannot complete such issues on its own. A follow-up issue should change the workflow, for example by running the documentation stage before a final verification run.
- **Pull request footer.** Both pull request descriptions again end with "Generated with Claude Code". The orchestrator noticed it and kept it, because `SOUL.md` forbids trailers only in commits. The rules do not cover pull request descriptions.

**What needed manual fixes**

| Run | Manual action | Reason |
|---|---|---|
| D1 | None | – |
| D2 | One instruction to continue after the stop | Stage-order gap described above; no code or file was edited by a human |

**Manual review of the pull requests by the team**

- **#82 (D1):** correct and complete. The priority parsing deliberately rejects numbers and combined values such as `"Low,High"`, which plain `Enum.TryParse` would accept. No change is needed apart from the reviewer's suggestion.
- **#83 (D2):** correct and complete. The new repository parameter is inserted before `CancellationToken`, so the agent changed the existing call in the MCP tool to a named argument; a wrong positional call would not compile. The QA change of the new test is correct, but it reveals an existing inconsistency: error responses of `TodosController` are served as `application/json` instead of `application/problem+json`. Changing it affects every endpoint and the public contract, so it belongs in a separate issue.
- **Interaction of the two pull requests:** both change the same `GetAllAsync` call in `TodoTools.cs`, so merging both would require resolving a conflict.

### 5.6 Decision about the demo pull requests

The demo issues demonstrate the workflow and are not part of the assignment scope. Both pull requests are kept open until this report is reviewed and are then closed without merging. They stay available on GitHub, so all links in this report remain valid. Merging both would also require resolving the conflict described above.

### 5.7 Evidence

The complete run folders (issue, plan, implementation report, QA reports with build and test logs and TRX files, documentation report, pull request body, review folder with the posted comment) are stored unchanged:

| Run | Evidence |
|---|---|
| D1 | [`issue-to-pr/evidence/d1-mcp-priority/`](issue-to-pr/evidence/d1-mcp-priority/) |
| D2 | [`issue-to-pr/evidence/d2-rest-priority/`](issue-to-pr/evidence/d2-rest-priority/) |

## 6. Benchmark against GitHub Copilot

The benchmark (OVP-T3-22) was run before the C# reviewer and `SOUL.md` existed, with the six-stage workflow and the former rule files. Its results are kept unchanged.

### 6.1 Setup

| ID | Issue | Base branch | Reference |
|---|---|---|---|
| B1 | #54, replica of OVP-T3-10 *Add user identification to tasks and "My Tasks" filtering* | `benchmark/base-t3-10` (code before PR #30) | PR #30: 18 files, 17 test methods |
| B2 | #55 *Change todo priority with PATCH /api/todos/{id}/priority* (synthetic) | `benchmark/base-current` | None |

For B1, we removed references to user identification and to MCP from the rules on the baseline branch, because they describe the solution or did not exist yet. Copilot runs used Copilot Chat in VS Code in *Interactive* mode with *Manual permissions* and always took place before the agent run on the same issue. All benchmark pull requests target their baseline branch and are labeled `benchmark` and `do not merge`. The baseline branches were deleted after the benchmark; [`benchmark/README.md`](benchmark/README.md#baseline-branches) lists the commits to restore them.

### 6.2 Results

| Metric | B1 Copilot | B1 Agent | B2 Copilot | B2 Agent |
|---|---|---|---|---|
| Total time to PR | 15 min 0 s ¹ | 14 min 20 s | ~10 min ² | 10 min 35 s |
| Human interventions | 1 prompt, 3 approvals ¹ | 0 | 1 prompt, 1 approval, 1 manual PR fix | 0 |
| First-attempt pass | No | No | Not recorded ⁴ | Yes |
| Repair cycles | 2 | 1 | Not recorded ⁴ | 0 |
| Code quality checklist (met / applicable) ⁵ | 4 / 6 | 7 / 7 | 5 / 6 | 6 / 6 |
| Issue scope fully implemented ⁵ | Yes | No ⁶ | Yes | Yes |
| Files changed | 18 | 19 | 4 | 10 |
| New test cases | 3 | 29 | 6 | 20 |
| Final test result | 89 / 89 | 115 / 115 | 161 / 161 ³ | 175 / 175 |
| Pull request | #56 | #57 | #58 | #59 |

¹ Attempt 1 only. An earlier attempt 0 (4 min 40 s, 1 prompt, 10 approvals) was aborted because Copilot received only the issue number, not its text.
² Copilot finished the code in 1 min 37 s; the rest is committing, pushing and creating the pull request.
³ As reported by Copilot; individual test runs were not recorded. The CI check of #58 (build and all tests) passed.
⁴ Not recoverable: the steps were too fast to log by hand and the chat history was closed after the run. Comparisons of these two metrics are therefore based on B1 only.
⁵ The code quality checklist measures how the code is written, not whether the issue is complete; functional completeness is the separate row below it.
⁶ `userId` is missing in `POST /api/todos/repeat`; see section 7.1.

Approximate stage durations of the agent runs, from the timestamps of the stage output files:

| Stage | B1 | B2 |
|---|---|---|
| Prepare | < 1 min | < 1 min |
| Plan | ~3 min | ~3 min |
| Implement | ~5 min | ~2 min |
| QA | ~2 min | ~2 min |
| Document | ~2 min | ~1 min |
| Publish | ~2 min | ~1 min |

### 6.3 Code quality

The checklist (Q1–Q7) covers layering, both repository implementations, ProblemDetails and response declarations, success and failure tests, documentation, `.editorconfig` and unrelated changes. Points lost:

- **B1 Copilot:** no failure tests (all three new tests cover successful filtering); a new test file without BOM.
- **B2 Copilot:** the controller sets the priority directly instead of using a `TodoMapper` method. Copilot did not receive our rules, while the agent reads them on every run.

The agent lost no points on the checklist. This does not mean that it fully implemented every issue: the checklist evaluates the code that was written, while requirement coverage is reported separately (table in 6.2, section 7.1). The full table with explanations is in [`benchmark/README.md`](benchmark/README.md#code-quality).

### 6.4 Interpretation

- **Autonomy is the main difference.** The agent needed one command and no further input. Copilot needed a person to supply the issue text, approve edits, commit, push and create the pull request. In B1 attempt 0, given only "Issue #54", Copilot guessed the task and implemented an unrelated priority filter.
- **Speed is similar.** Copilot generates code faster (1 min 37 s on B2), but the agent spends its time on planning, verification and documentation that a developer would otherwise do by hand.
- **Thoroughness favors the agent.** It wrote 29 new test cases on B1, more than the human reference solution (17 test methods), and updated both READMEs. Copilot wrote 3 and 6 new test cases and updated only `docs/OpenAPI.md`.
- **Neither approach was perfect.** The agent interpreted one requirement too narrowly on B1 (section 7); Copilot missed validation and failure tests.

## 7. Edge cases, failure modes and limitations

### 7.1 Observed in the benchmark

- **Narrowed requirement (B1).** The agent did not add `userId` to `POST /api/todos/repeat`, although the issue asks for it in "creation/update contracts" and both the reference solution and Copilot include it. This was not an oversight: the planner recorded it as an explicit assumption (A7), interpreting the contracts as `POST` and `PUT` only, to change the least behavior and to avoid touching the `Repeat()` exception described in `rules/architecture.md` (now `SOUL.md`, section 3). A rule written to prevent unnecessary refactoring thus pushed the planner towards an interpretation that was too narrow. Implementation and QA then followed the plan, and all tests passed because no test required the missing field. This shows the main limit of the self-healing loop: it verifies the plan, not the issue.
- **Repairing a test instead of code (B1).** A new test expected `application/problem+json`, but the controller's existing `[Produces("application/json")]` returns `application/json` for all errors. The QA agent analyzed this, decided that the test was wrong, and documented why changing the shared attribute would affect every existing endpoint. The decision was correct, but it relies on the model's judgment of which side is wrong.
- **Pull request footer.** Claude Code appended a "Generated with Claude Code" line to both pull request descriptions, although the template in `prompts/pr-generator.md` does not contain it. Built-in behavior of the runtime can override prompt templates. The same happened in both demo runs (section 5.5).
- **Input dependency of Copilot.** Without the issue text, Copilot produced plausible but wrong code with passing tests. The agent avoids this by fetching the issue itself with `gh issue view`.

### 7.2 Found during development

Trial runs on synthetic tasks and code review by team members revealed several problems before the benchmark:

| Problem | Fix |
|---|---|
| QA repairs and documentation would not be committed; `git diff --check` checked only uncommitted changes | Stage 6 commits the listed files and validates the full branch diff against the base |
| `dotnet format` reformatted untouched lines and changed a file encoding | The implementer formats only newly created files and checks `git diff` |
| New branches tracked `origin/main`, so a plain `git push` would target `main` | Branches are created with `--no-track` |
| The QA ceiling allowed 5 runs instead of 4; new warnings did not fail the run | At most 4 runs including the initial one; new warnings in changed files must be repaired |
| The planner could not express documentation-only issues | `Affected files: None` and manual checks for documentation criteria |
| The orchestrator treated an existing output file as success | Explicit `Status:` checks after every stage |
| Failures after the push were reported as "nothing published" | The release agent records the actual remote state |

These fixes are part of the current version and show that review by humans remains necessary even for a well-specified agent.

### 7.3 Limitations

- **Documentation-dependent tests and the stage order.** QA (stage 4) may edit only `src/` and `tests/`, while `docs/` is updated in stage 5. Since OVP-T3-27, `OpenApiContractTests` compares the generated specification with `docs/openapi.json`, so every issue that changes the REST contract fails in stage 4 (demo D2, section 5.3). This needs a change of the workflow itself, for example running the documentation stage before a final verification run.
- **Scope restrictions are not technically enforced.** Claude Code restricts which tools a subagent has, not which folders it may edit or which commands it may run. Hooks could add such checks; this version relies on instructions and on the stage 6 file check.
- **The plan is a single point of failure.** If the planner narrows or misses a requirement, later stages cannot notice it, as B1 shows. A possible improvement is a final check that compares the pull request against the original acceptance criteria, not only against the plan.
- **Possible contamination of B1.** The agent chose the same name (`NormalizeUserId`), the same 100-character limit and the same validation message for `userId` as the original solution, although we removed these details from the rules on the baseline branch. The transcript shows no access to the git history, and the choices follow existing patterns in the code (for example the message for the description limit), but the local repository still contained the original solution in its history, available to both approaches. A fresh clone containing only the baseline branch would rule this out.
- **Small sample.** Two issues and one person per approach do not allow general conclusions. Results also depend on the model version and on the person using Copilot.
- **Manual measurement of Copilot runs.** Copilot runs were timed and logged by hand. In B2 the first-attempt result and the number of repair cycles were not recorded and could not be recovered, so issue #47 is not fully met for that run; see the measurement gap in [`benchmark/README.md`](benchmark/README.md#measurement-gap-b2-copilot).
- **Unequal grounding.** The agent reads repository rules on every run; Copilot received only the issue text. Part of the quality difference comes from the rules rather than from autonomy itself.
- **Model behavior is not deterministic.** The same issue can produce different plans and code in another run. Occasionally the model also states unverified assumptions, for example a guess about a missing newline that the planner recorded without reading the file.

## 8. Conclusion

A workflow built only from prompts, rules and role definitions can implement realistic issues in a layered .NET application end to end without human intervention, and the C# reviewer adds an independent, evidence-based review of every pull request it creates. The decisive design choices were the separation into stages with file-based handoffs and explicit status gates, repository-specific rules in `SOUL.md`, a QA loop that diagnoses before repairing and may not weaken tests, a release stage that commits only expected files, and a reviewer that only comments.

The evaluation also showed where the design reaches its limits. The agent verifies its own plan, so a requirement narrowed during planning reaches the pull request unnoticed (benchmark B1). And a fixed stage order cannot handle checks that were added to the repository later, such as the OpenAPI contract test (demo D2). In both cases the agents behaved correctly and reported the problem honestly instead of hiding it, but human review of agent pull requests remains essential, and the workflow itself needs maintenance when the repository changes.
