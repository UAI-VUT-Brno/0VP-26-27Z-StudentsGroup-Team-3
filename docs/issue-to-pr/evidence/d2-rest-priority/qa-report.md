Status: passed

# QA report: #81 Demo: Add a priority filter to GET /api/todos

First run passed: no
Runs: 3
Repair cycles: 1
Final result: 168/168 tests passed, build succeeded, 0 new warnings, 0 existing warnings

New tests: 12 test cases (11 methods; the invalid-priority theory has 2 cases), all passing in run 3.
`git diff --check`: passed after run 3.

## Runs

| Run | Build | Tests passed / total | New warnings | Problems found | Files changed by the following repair |
|---|---|---|---|---|---|
| 1 | succeeded | 165 / 168 | 0 | `PriorityTodoApiTests.GetAll_InvalidPriority_ReturnsValidationProblemDetails` (`Urgent`, `5`) fail on the media type assertion; `OpenApiContractTests.GeneratedOpenApi_MatchesCommittedSpecification` fails (expected, `docs/openapi.json` not updated yet) | `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` |
| 2 | succeeded | 167 / 168 | 0 | `OpenApiContractTests.GeneratedOpenApi_MatchesCommittedSpecification` fails only because of the intended contract change; loop paused (not repairable in `src/`/`tests/`), handed to stage 5 | none (stage 5 updated `docs/`, not QA) |
| 3 | succeeded | 168 / 168 | 0 | None. Rerun after stage 5 updated `docs/openapi.json`, `docs/OpenAPI.md`, `README.md`, `README.cs.md`; `GeneratedOpenApi_MatchesCommittedSpecification` now passes | none |

Runs 1 and 2 are documented in detail in `qa-report-run1-failed.md`.

## Diagnoses

### Repair cycle 1

- **Problem:** `PriorityTodoApiTests.GetAll_InvalidPriority_ReturnsValidationProblemDetails(priority: "Urgent")` and `(priority: "5")`, `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs:177`: `Assert.Equal() Failure: Strings differ`, expected `"application/problem+json"`, actual `"application/json"`. The status assertion (400) passed for both values.
- **Root cause:** `TodosController` has a class-level `[Produces("application/json")]` (`src/UAI.ZeroVP.API/Controllers/TodosController.cs:17`), which sets the content type of every result of the controller, including the automatic `ValidationProblemDetails` from `[ApiController]`. This is existing, controller-wide behavior, and the committed OpenAPI documents the 400 response of `GET /api/todos` as `application/json`. AC4 / R4 in the plan require "400 with `ValidationProblemDetails`" (body shape), which the response meets; only the plan's test-table detail assumed `application/problem+json`. Changing `[Produces]` would change the content types of every endpoint in the public contract, which is out of scope (SOUL.md section 2, plan "Out of scope").
- **Fix:** The test asserts the exact media type the API returns, `application/json`, with a comment naming the `[Produces]` reason. The assertion stays an exact equality; all other assertions (status 400 in the response and body, non-empty `title`, `errors` containing `priority` with non-empty messages) are unchanged. Deviation from the plan's test table, recorded for the reviewer.

### Contract test between run 2 and run 3

- `OpenApiContractTests.GeneratedOpenApi_MatchesCommittedSpecification` failed in runs 1 and 2 only because `docs/openapi.json` did not yet contain the intended contract change. QA may not edit `docs/` (SOUL.md section 8), so no repair cycle was spent on it. Stage 5 applied the three recorded differences (see `docs.md`); run 3 confirms the generated specification now matches the committed one. No QA code change was made for this.

### Undefined numeric value (`priority=5`)

- `GET /api/todos?priority=5` returns 400 with `ValidationProblemDetails` and an `errors.priority` entry (passes in runs 2 and 3). The enum model binder rejects it, so the plan's `[EnumDataType]` fallback was not needed and was not applied.

## Files changed by repairs

- `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` (repair cycle 1, uncommitted)

No files were changed in this rerun. The working tree also contains the uncommitted stage 5 documentation changes (`docs/openapi.json`, `docs/OpenAPI.md`, `README.md`, `README.cs.md`), which QA did not edit.

## Warnings

### New warnings in changed files

- None

### Existing warnings in unchanged files

- None

## Remaining failures

- None

## Notes

- Environment: Windows, .NET SDK, `DOTNET_CLI_UI_LANGUAGE=en`; no environment problems.
- Run 3 commands: `dotnet build UAI.ZeroVP.sln --configuration Release`, `dotnet test UAI.ZeroVP.sln --configuration Release --no-build --logger "trx;LogFileName=run-3.trx"`, `git diff --check`. Counts are taken from `run-3.trx` (total 168, passed 168, failed 0).
- `git status --porcelain` after run 3: `README.cs.md`, `README.md`, `docs/OpenAPI.md`, `docs/openapi.json` (stage 5) and `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` (QA repair). No other file changed. Nothing was committed.
- Logs of runs 1 and 2 are kept; run 3 logs are new files.

Logs: `.issue-to-pr/81/qa/` (`run-1-*`, `run-2-*`, `run-3-build.log`, `run-3-test.log`, `run-3.trx`)
