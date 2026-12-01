# Plan: #81 Demo: Add a priority filter to GET /api/todos

Status: ready
Task ID: none in the issue title; the issue number is used (SOUL.md section 7): branch part `t3-81`, commit scope `#81`, for example `feat(#81): Add priority filter to GET /api/todos`
Branch: feat/t3-81-todo-priority-filter

## Goal

`GET /api/todos` accepts an optional `priority` query parameter (`Low`, `Normal`, `High`) that can be combined with `isCompleted` and `userId`, rejects invalid values with 400 `ValidationProblemDetails`, and is documented in the XML comments, `docs/OpenAPI.md` and the committed `docs/openapi.json`.

## Requirements

- R1: Add an optional `priority` query parameter of type `TodoPriority?` (`Low`, `Normal`, `High`) to `GET /api/todos`; when supplied, only todos with exactly that priority are returned.
- R2: When `priority` is omitted, todos of all priorities are returned, as today. Ordering (priority descending, then `CreatedAtUtc`) stays unchanged.
- R3: `priority` can be combined with the existing `isCompleted` and `userId` filters; all supplied filters must match.
- R4: An invalid `priority` value returns `400 Bad Request` with `ValidationProblemDetails`.
- R5: Tests cover the success and failure cases.
- R6: Update the XML comments of `TodosController.GetAll`, `docs/OpenAPI.md` and `docs/openapi.json`, so that `OpenApiContractTests` passes.

## Acceptance criteria

- AC1: `GET /api/todos?priority=High` returns only high-priority todos (verified by: `GetAll_WithPriorityHigh_ReturnsOnlyHighPriorityTodos`, `GetAll_WithPriority_ReturnsOnlyMatchingTodos`, `GetAllAsync_FilterByPriority_ReturnsOnlyItemsWithThatPriority` for both repositories)
- AC2: Omitting `priority` keeps the current behavior (verified by: `GetAll_WithoutPriority_ReturnsTodosOfAllPriorities`, plus all existing `GetAll`/`GetAllAsync` tests, which must keep passing unchanged except for the call-site updates listed below)
- AC3: Combined filters work together (verified by: `GetAll_WithPriorityUserIdAndIsCompleted_CombinesFilters`, `GetAllAsync_PriorityAndOtherFilters_CombinesFilters`)
- AC4: An invalid value returns 400 with `ValidationProblemDetails` (verified by: `GetAll_InvalidPriority_ReturnsValidationProblemDetails` with the values `Urgent` and `5`)
- AC5: Tests cover success and failure cases (verified by: the **Tests** table; failure tests are `GetAll_InvalidPriority_ReturnsValidationProblemDetails`, `GetAll_PriorityWithoutMatches_ReturnsEmptyList`, `GetAllAsync_PriorityWithoutMatches_ReturnsEmptyList` for both repositories)
- AC6: `docs/OpenAPI.md` and `docs/openapi.json` are updated and all tests pass (verified by: `OpenApiContractTests.GeneratedOpenApi_MatchesCommittedSpecification` and the full suite; manual check: `docs/OpenAPI.md` documents the `priority` query parameter, its values, combination with the other filters and the 400 case)

## Assumptions

- Filtering is implemented in the repository, next to the existing `isCompleted` and `userId` filters (SOUL.md section 3, "Storage operations"), not in the controller. `ITodoRepository.GetAllAsync` gets a new optional parameter `TodoPriority? priority = null`, placed after `userId` and before `cancellationToken`. Existing callers that pass only `isCompleted`/`userId` by name or omit them keep compiling.
- The controller parameter is `[FromQuery] TodoPriority? priority`, placed after `userId` and before `cancellationToken`. This order determines the order in the OpenAPI `parameters` array (`isCompleted`, `userId`, `priority`), which the contract test compares exactly.
- Validation relies on standard MVC model binding plus `[ApiController]`: a non-member name (for example `Urgent`) and an undefined numeric value (for example `5`) are rejected by the enum model binder with a model state error, which produces the automatic 400 `ValidationProblemDetails` (same mechanism as `isCompleted=not-a-boolean`, covered by `ApiValidationTests.InvalidKnownQueryValue_ReturnsValidationProblemDetails`). No `[EnumDataType]` attribute is added to the parameter, so the generated OpenAPI schema stays a plain reference to `TodoPriority`. If QA finds that `priority=5` is accepted, the minimal repair is to add `[EnumDataType(typeof(TodoPriority), ErrorMessage = "Priority must be Low, Normal or High.")]` to the parameter and then verify that `docs/openapi.json` still matches.
- Standard model binding behavior is kept and not tested as a requirement: enum names are matched case-insensitively (`priority=high` works) and defined numeric values bind (`priority=2` is `High`); an empty value (`priority=`) binds to `null` and means no filter, like the empty `userId`. These are documented in `docs/OpenAPI.md` only as far as they are verified.
- The MCP tool `list_todos` does not get a priority filter (not requested; MCP is out of scope). `TodoTools.ListTodos` changes only so that it still compiles: its positional `cancellationToken` argument becomes a named argument. No behavior change, so `docs/mcp.md` does not change.
- `README.md` and `README.cs.md` list the `GET /api/todos` filters in their endpoint tables (line 100 and line 101). They are updated with one short mention of `?priority=` so the user documentation does not become inaccurate (SOUL.md section 4, "Setup, configuration or usage"; section 5, bilingual READMEs).
- The issue does not override any rule of SOUL.md sections 3–7.

## Affected files

| File | Layer | Change | Reason | Covers |
|---|---|---|---|---|
| `src/UAI.ZeroVP.Data/Abstractions/ITodoRepository.cs` | Data | modify | Add `TodoPriority? priority = null` to `GetAllAsync` after `userId`, add `using UAI.ZeroVP.DTO;`, update the summary to "...by completion status, owner and priority." and add `<param name="priority">Priority filter; <c>null</c> = no filter (all priorities).</param>` | R1, R2, R3 |
| `src/UAI.ZeroVP.Data/InMemory/InMemoryTodoRepository.cs` | Data | modify | Same signature in `GetAllAsync`; add `.Where(item => priority is null \|\| item.Priority == priority)` after the `userId` filter, before ordering. `using UAI.ZeroVP.DTO;` already exists | R1, R2, R3 |
| `src/UAI.ZeroVP.Data/Json/JsonFileTodoRepository.cs` | Data | modify | Identical change to `GetAllAsync` (same filter, same position). `using UAI.ZeroVP.DTO;` already exists | R1, R2, R3 |
| `src/UAI.ZeroVP.API/Controllers/TodosController.cs` | API | modify | Add `[FromQuery] TodoPriority? priority` to `GetAll` between `userId` and `cancellationToken`; pass it to `GetAllAsync` as a named argument (`priority: priority, cancellationToken: cancellationToken` or keep positional order `isCompleted, NormalizeUserId(userId), priority, cancellationToken`); update the XML comments exactly as in step 4 of **Implementation order**. Keep the existing `[ProducesResponseType]` for 200 and 400 | R1, R3, R4, R6 |
| `src/UAI.ZeroVP.API/Mcp/TodoTools.cs` | API | modify | Compile fix only: in `ListTodos`, pass `cancellationToken: cancellationToken` as a named argument to `GetAllAsync` (a positional `CancellationToken` in the third position would no longer compile). No new tool parameter, no behavior change | R1 (consequence of the interface change) |
| `tests/UAI.ZeroVP.Tests/Controllers/TodosControllerTests.cs` | Tests | modify | Existing `GetAll_EmptyRepository_ReturnsOkWithEmptyList` call: add `priority: null` (call-site update, no weakened assertion); add new test `GetAll_WithPriority_ReturnsOnlyMatchingTodos` | R5 |
| `tests/UAI.ZeroVP.Tests/Performance/PerformanceProfilingTests.cs` | Tests | modify | Call-site update only: `_todosController.GetAll(null, null, ct)` becomes `_todosController.GetAll(null, null, null, ct)` | R1 (consequence of the signature change) |
| `tests/UAI.ZeroVP.Tests/Data/InMemoryTodoRepositoryTests.cs` | Tests | modify | New repository tests for the priority filter | R5 |
| `tests/UAI.ZeroVP.Tests/Data/JsonFileTodoRepositoryTests.cs` | Tests | modify | New repository tests for the priority filter with the existing isolated temp storage (`_tempFilePath`) | R5 |
| `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` | Tests | add | HTTP integration tests, modeled on `UserTodoApiTests.cs`: `WebApplicationFactory<Program>`, environment `Production`, `ITodoRepository` replaced by `InMemoryTodoRepository` with `SeedSampleData = false`, `JsonStringEnumConverter` for reading DTOs | R1–R5 |

## Tests

| Test file | Test name | Type | Covers |
|---|---|---|---|
| `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` | `GetAll_WithPriorityHigh_ReturnsOnlyHighPriorityTodos` (create one `Low`, one `Normal`, two `High`; `GET /api/todos?priority=High` returns exactly the two high todos, all with `Priority == High`) | success | AC1 |
| `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` | `GetAll_WithoutPriority_ReturnsTodosOfAllPriorities` (create one todo per priority; `GET /api/todos` returns all three, ordered High, Normal, Low) | success | AC2 |
| `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` | `GetAll_WithPriorityUserIdAndIsCompleted_CombinesFilters` (todos: karel/High/open, karel/High/completed via `POST /api/todos/{id}/complete`, karel/Low/open, jana/High/open; `?priority=High&userId=karel&isCompleted=false` returns only karel/High/open; `?priority=High&userId=karel&isCompleted=true` returns only karel/High/completed) | success | AC3 |
| `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` | `GetAll_PriorityWithoutMatches_ReturnsEmptyList` (only `Normal` todos exist; `?priority=Low` returns 200 with an empty array) | failure (no match) | AC5 |
| `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` | `GetAll_InvalidPriority_ReturnsValidationProblemDetails` (`[Theory]` with `[InlineData("Urgent")]` and `[InlineData("5")]`; assert status 400, media type `application/problem+json`, body `status` = 400, a non-empty `title`, and an `errors` object containing the key `priority` with at least one non-empty message) | failure (validation) | AC4 |
| `tests/UAI.ZeroVP.Tests/Controllers/TodosControllerTests.cs` | `GetAll_WithPriority_ReturnsOnlyMatchingTodos` (seed `InMemoryTodoRepository` with `SeedSampleData = false` with one `High` and one `Low` item, call `GetAll(isCompleted: null, userId: null, priority: TodoPriority.High, cancellationToken: CancellationToken.None)`, assert `OkObjectResult` with a single `High` DTO) | success | AC1 |
| `tests/UAI.ZeroVP.Tests/Data/InMemoryTodoRepositoryTests.cs` | `GetAllAsync_FilterByPriority_ReturnsOnlyItemsWithThatPriority` | success | AC1 |
| `tests/UAI.ZeroVP.Tests/Data/InMemoryTodoRepositoryTests.cs` | `GetAllAsync_PriorityAndOtherFilters_CombinesFilters` (`isCompleted`, `userId` and `priority` together) | success | AC3 |
| `tests/UAI.ZeroVP.Tests/Data/InMemoryTodoRepositoryTests.cs` | `GetAllAsync_PriorityWithoutMatches_ReturnsEmptyList` | failure (no match) | AC5 |
| `tests/UAI.ZeroVP.Tests/Data/JsonFileTodoRepositoryTests.cs` | `GetAllAsync_FilterByPriority_ReturnsOnlyItemsWithThatPriority` (add items with one instance, filter with a second instance on the same `_tempFilePath`, as in `UserId_PersistsAcrossRepositoryInstances`) | success | AC1 |
| `tests/UAI.ZeroVP.Tests/Data/JsonFileTodoRepositoryTests.cs` | `GetAllAsync_PriorityWithoutMatches_ReturnsEmptyList` | failure (no match) | AC5 |
| `tests/UAI.ZeroVP.Tests/Integration/OpenApiContractTests.cs` (existing, unchanged) | `GeneratedOpenApi_MatchesCommittedSpecification` | success | AC6 |

Test conventions: `// Arrange`, `// Act`, `// Assert` comments in unit and repository tests; repository tests use `TodoItem` initializers with all required members (`Id`, `Title`, `CreatedAtUtc`, `UpdatedAtUtc`, plus `Priority`), optionally via a private helper similar to `CreateUserItem` that takes a `TodoPriority`. Never touch `data/todos.json`.

## Public contract changes

- `GET /api/todos`: new optional query parameter `priority` (`Low` | `Normal` | `High`, schema `#/components/schemas/TodoPriority`). Backward compatible: omitting it behaves exactly as before. Invalid values return 400 `ValidationProblemDetails` (the 400 response is already declared and documented for this operation).
- Operation summary and description of `GET /api/todos` change (XML comments).
- No DTO, MCP tool or configuration change. `ITodoRepository.GetAllAsync` gains an optional parameter (internal contract, both implementations updated).

## Documentation impact

| File | Change |
|---|---|
| `docs/openapi.json` | Update the `get` operation of `/api/todos` (currently lines 35–85) so that it matches the generated document. Required changes: (1) `summary` becomes `"Returns a list of todos, optionally filtered by completion status, user and priority."`; (2) `description` becomes `"All filters are optional and can be combined.\r\nUser identifiers are matched exactly and are case-sensitive.\r\nAn empty or whitespace-only user identifier is ignored."` (keep the `\r\n` separators used throughout the file); (3) append a third entry to `parameters`, after `userId`: `{ "name": "priority", "in": "query", "description": "Optional priority filter (Low, Normal, High); omit for todos of all priorities.", "schema": { "$ref": "#/components/schemas/TodoPriority" } }`. No other part of the file changes; the `TodoPriority` component already exists (lines 719–726). Preferred method: regenerate as described in `docs/OpenAPI.md`, section "Regenerating the OpenAPI Specification" (`dotnet run --project src/UAI.ZeroVP.API --configuration Release`, then `Invoke-WebRequest -Uri http://localhost:5258/openapi/v1.json -OutFile docs/openapi.json`), and review that the diff contains only these three changes. If the agent editing `docs/` may not run `dotnet` (Release agent, see **Risks**), apply the three changes by hand exactly as given; the contract test (stage 4 rerun or the stage 7 reviewer build) is the verification. Keep UTF-8, CRLF and 2-space indentation |
| `docs/OpenAPI.md` | Add a section "Priority Filtering" (after "User Identification and \"My Tasks\" Filtering", before "Optimistic Concurrency Control") with a request/result table: `GET /api/todos?priority=High` (only high-priority todos), `GET /api/todos?priority=High&isCompleted=false` (open high-priority todos), `GET /api/todos?priority=High&userId=karel&isCompleted=false` (open high-priority todos of `karel`); state that the values are `Low`, `Normal`, `High`, that omitting the parameter returns todos of all priorities, that all filters can be combined, and that an invalid value (for example `priority=Urgent`) returns `400 Bad Request` with `ValidationProblemDetails`. In "Request Validation and Error Handling", extend the "Invalid Query Values" bullet with `priority=Urgent` as a second example. The endpoint table (`GET /api/todos` 200, 400) stays unchanged |
| `README.md` | Endpoint table line 100: list the new filter, for example "List todos; optional `?isCompleted=true` or `false`, `?userId=` and `?priority=Low\|Normal\|High` filters" |
| `README.cs.md` | Endpoint table line 101: same change in Czech, for example "Seznam úkolů; volitelné filtry `?isCompleted=true` nebo `false`, `?userId=` a `?priority=Low\|Normal\|High`" |

## Implementation order

1. `ITodoRepository.GetAllAsync`: add `TodoPriority? priority = null` between `userId` and `cancellationToken`, `using UAI.ZeroVP.DTO;` and the XML `<param>`.
2. `InMemoryTodoRepository.GetAllAsync` and `JsonFileTodoRepository.GetAllAsync`: same signature, add the `priority` `Where` clause after the `userId` clause. Keep ordering and cloning unchanged.
3. `TodoTools.ListTodos`: change the `GetAllAsync` call to pass `cancellationToken: cancellationToken` by name. Nothing else.
4. `TodosController.GetAll`: add the parameter and pass it through; replace the XML comments with:
   ```csharp
   /// <summary>
   /// Returns a list of todos, optionally filtered by completion status, user and priority.
   /// </summary>
   /// <remarks>
   /// All filters are optional and can be combined.
   /// User identifiers are matched exactly and are case-sensitive.
   /// An empty or whitespace-only user identifier is ignored.
   /// </remarks>
   /// <param name="isCompleted">
   /// Optional completion status filter; omit for all items.
   /// </param>
   /// <param name="userId">
   /// Optional user identifier ("My Tasks"); omit for todos of all users.
   /// </param>
   /// <param name="priority">
   /// Optional priority filter (Low, Normal, High); omit for todos of all priorities.
   /// </param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <response code="200">
   /// List of todos sorted by priority and creation date.
   /// </response>
   /// <response code="400">Invalid query parameter value.</response>
   ```
   These texts must stay identical to the strings planned for `docs/openapi.json`; if they are changed, the `docs/openapi.json` instructions must change with them.
5. Update the existing call sites in `TodosControllerTests.GetAll_EmptyRepository_ReturnsOkWithEmptyList` (`priority: null`) and `PerformanceProfilingTests` (`GetAll(null, null, null, ct)`).
6. Add the repository tests (both repositories), the controller unit test and `Integration/PriorityTodoApiTests.cs`. New `.cs` files: UTF-8 with BOM, CRLF, 4 spaces, file-scoped namespace `UAI.ZeroVP.Tests.Integration`, XML `<summary>` on the class as in `UserTodoApiTests`.
7. Commit production code and tests (for example `feat(#81): Add priority filter to GET /api/todos` and `test(#81): Cover priority filter and invalid values`); `git diff --check` before each commit.
8. Documentation (`docs/openapi.json`, `docs/OpenAPI.md`, `README.md`, `README.cs.md`) as listed in **Documentation impact**, by the agent allowed to edit `docs/` (stage 5), committed as `docs(#81): ...`.

## Risks

- **Workflow ordering for `docs/openapi.json` (important for the orchestrator).** The new query parameter necessarily changes the generated OpenAPI document, so `OpenApiContractTests.GeneratedOpenApi_MatchesCommittedSpecification` will fail as long as `docs/openapi.json` is not updated. Under SOUL.md section 8 only the Release agent in the `document` stage (stage 5) may edit `docs/`, but the QA stage (stage 4) runs before it, may only edit `src/` and `tests/`, and must not weaken that test. Expected consequence: in stage 4 this single test fails for a reason that cannot be repaired in `src/`/`tests/`. The plan does not resolve this by bending a boundary. The orchestrator has to decide, for example: run the `document` stage (which applies the exact `docs/openapi.json` changes above) before the final QA verification, or otherwise treat this one failure explicitly. It must never be hidden. Every other test must pass in stage 4.
- **Exact generated output.** The planned `docs/openapi.json` fragment assumes that `Microsoft.AspNetCore.OpenApi` 10.0.12 renders a nullable enum query parameter like the existing `bool?` parameter: the nullability is dropped and the schema is a plain `{"$ref": "#/components/schemas/TodoPriority"}`. If the generator emits a different shape (for example a `oneOf` with `null`), a hand-edited file will not match. Regenerating via the documented `dotnet run` + `Invoke-WebRequest` procedure avoids this; otherwise the contract test or the stage 7 reviewer reveals the difference, and the fix is to copy the generated fragment.
- **Undefined numeric enum values.** Assumed rejected by the MVC enum model binder (`priority=5` -> 400). If not, see the fallback in **Assumptions** (`[EnumDataType]`), and re-check `docs/openapi.json` after it.
- **Interface signature change.** Any caller that passes `cancellationToken` positionally as the third argument of `GetAllAsync` breaks the build. Only `TodosController.GetAll` and `TodoTools.ListTodos` do so (checked with Grep); all test callers use named arguments or none. Two test call sites of `TodosController.GetAll` must be updated (step 5).
- No new NuGet packages, no changes to CI, Docker or `.editorconfig`.

## Out of scope

- A priority filter for the MCP tool `list_todos` and changes to `docs/mcp.md`.
- Changes to ordering, `TodoPriority` values, DTOs, `TodoMapper` or the `Repeat()` construction pattern.
- New response codes for `GET /api/todos`, changes to `Program.cs` OpenAPI transformers, and changes to `OpenApiContractTests`.
- Case-sensitive enum matching or rejecting numeric enum names; standard model binding behavior is kept.
- Refactoring or reformatting unrelated code and tests.
