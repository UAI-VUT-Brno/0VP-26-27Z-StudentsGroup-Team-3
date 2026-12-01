Status: failed

# QA report: #81 Demo: Add a priority filter to GET /api/todos

First run passed: no
Runs: 2
Repair cycles: 1
Final result: 167/168 tests passed, build succeeded, 0 new warnings, 0 existing warnings

New tests: 12 test cases (11 methods; the invalid-priority theory has 2 cases), all passing in run 2.

## Runs

| Run | Build | Tests passed / total | New warnings | Problems found | Files changed by the following repair |
|---|---|---|---|---|---|
| 1 | succeeded | 165 / 168 | 0 | `PriorityTodoApiTests.GetAll_InvalidPriority_ReturnsValidationProblemDetails` (`Urgent`, `5`) fail on the media type assertion; `OpenApiContractTests.GeneratedOpenApi_MatchesCommittedSpecification` fails (expected, `docs/openapi.json` not updated yet) | `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` |
| 2 | succeeded | 167 / 168 | 0 | `OpenApiContractTests.GeneratedOpenApi_MatchesCommittedSpecification` fails only because of the intended contract change; loop stopped (not repairable in `src/`/`tests/`) | none |

`git diff --check` passed after run 2.

## Diagnoses

### Repair cycle 1

- **Problem:** `PriorityTodoApiTests.GetAll_InvalidPriority_ReturnsValidationProblemDetails(priority: "Urgent")` and `(priority: "5")`, `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs:177`: `Assert.Equal() Failure: Strings differ`, expected `"application/problem+json"`, actual `"application/json"`. The status assertion on line 176 (400) passed for both values.
- **Root cause:** `TodosController` is annotated at class level with `[Produces("application/json")]` (`src/UAI.ZeroVP.API/Controllers/TodosController.cs:17`). That filter sets the content type of every result of the controller, including the automatic `ValidationProblemDetails` produced by `[ApiController]`. This is existing, controller-wide behavior (the existing `isCompleted=not-a-boolean` 400 response has the same media type; `ApiValidationTests` does not assert it), and the committed OpenAPI documents the 400 response of `GET /api/todos` as `application/json` with `ValidationProblemDetails`. The plan's acceptance criterion AC4 / requirement R4 requires "400 with `ValidationProblemDetails`" (body shape), which the response fulfills; only the plan's test-table detail assumed `application/problem+json`, which does not match how this repository behaves. Changing production code (removing or altering `[Produces]`) would change the content types of every endpoint in the public OpenAPI contract, which is out of scope (SOUL.md section 2 "Keep changes small", plan "Out of scope").
- **Fix:** The test now asserts the exact media type the API actually returns, `application/json`, with a comment naming the `[Produces]` reason. The assertion remains an exact equality; all other assertions (status 400 in the response and body, non-empty `title`, `errors` containing the key `priority` with non-empty messages) are unchanged. Deviation from the plan's test table, recorded here for the reviewer.

### Undefined numeric value (`priority=5`)

- Verified in run 1 and run 2: `GET /api/todos?priority=5` returns 400 with `ValidationProblemDetails` and an `errors.priority` entry (the theory case `"5"` passes completely in run 2). The enum model binder rejects it, so the plan's `[EnumDataType]` fallback is **not** needed and was not applied.

## Files changed by repairs

- `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs`

## Warnings

### New warnings in changed files

- None

### Existing warnings in unchanged files

- None

## Remaining failures

- `OpenApiContractTests.GeneratedOpenApi_MatchesCommittedSpecification` (`tests/UAI.ZeroVP.Tests/Integration/OpenApiContractTests.cs:52`): "The generated OpenAPI specification differs from docs/openapi.json. Regenerate the committed specification after changing the API contract."
- **Reason for stopping:** the failure is caused solely by the intended contract change of issue #81. The only fix is updating `docs/openapi.json`, which QA may not edit (SOUL.md section 8; only the Release agent in stage 5 may edit `docs/`). The test must not be skipped or weakened. Per the orchestrator's instruction, no repair cycles were spent on it. It must be resolved by stage 5 and verified again (rerun of `dotnet test`, or the stage 7 reviewer build).
- **Exact difference** between the generated document and the committed `docs/openapi.json` (compared after the test's own normalization: `servers` removed, line endings normalized). Everything else in the document is identical, including `tags` and `responses` of this operation and the existing `components.schemas.TodoPriority` (`{"enum":["Low","Normal","High"],"description":"Todo item priority. Shared enum used by both the API contract and the data layer."}`). Only `paths./api/todos.get` differs, in three places:
  1. `summary`
     - committed: `"Returns a list of todos, optionally filtered by completion status and user."`
     - generated: `"Returns a list of todos, optionally filtered by completion status, user and priority."`
  2. `description`
     - committed: `"Both filters are optional and can be combined.\r\nUser identifiers are matched exactly and are case-sensitive.\r\nAn empty or whitespace-only user identifier is ignored."`
     - generated: `"All filters are optional and can be combined.\r\nUser identifiers are matched exactly and are case-sensitive.\r\nAn empty or whitespace-only user identifier is ignored."`
  3. `parameters`: the generated array has a third entry after `isCompleted` and `userId` (both unchanged):
     ```json
     {
       "name": "priority",
       "in": "query",
       "description": "Optional priority filter (Low, Normal, High); omit for todos of all priorities.",
       "schema": {
         "$ref": "#/components/schemas/TodoPriority"
       }
     }
     ```
     The nullable enum is rendered as a plain `$ref` (no `oneOf`/`null`), exactly as the plan's `docs/openapi.json` instructions predicted. Applying the three changes listed in plan.md, **Documentation impact**, `docs/openapi.json` row, by hand will make the test pass.

## Notes

- Environment: Windows, .NET SDK with `DOTNET_CLI_UI_LANGUAGE=en`; no environment problems.
- To capture the generated specification without `dotnet run` (not an allowed QA command), a temporary diagnostic test (`tests/UAI.ZeroVP.Tests/Integration/TmpQaSpecDump.cs`) was created, run alone with `dotnet test --filter` between run 1 and run 2 (not counted as a verification run), and deleted immediately afterwards. It wrote the generated document to the session scratchpad only, outside the repository. It is not in the working tree; `git status` after run 2 shows only the repaired test file.
- No file outside `src/` and `tests/` was changed by QA apart from this report and the logs in the run folder. Nothing was committed.

Logs: `.issue-to-pr/81/qa/`
