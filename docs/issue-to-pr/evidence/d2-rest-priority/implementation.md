Status: done

# Implementation: #81 Demo: Add a priority filter to GET /api/todos

Branch: feat/t3-81-todo-priority-filter

## Changed files

| File | Change | Covers |
|---|---|---|
| `src/UAI.ZeroVP.Data/Abstractions/ITodoRepository.cs` | modify | R1, R2, R3 |
| `src/UAI.ZeroVP.Data/InMemory/InMemoryTodoRepository.cs` | modify | R1, R2, R3 |
| `src/UAI.ZeroVP.Data/Json/JsonFileTodoRepository.cs` | modify | R1, R2, R3 |
| `src/UAI.ZeroVP.API/Controllers/TodosController.cs` | modify | R1, R3, R4, R6 (XML comments) |
| `src/UAI.ZeroVP.API/Mcp/TodoTools.cs` | modify (compile fix only, named `cancellationToken:`) | R1 (consequence) |
| `tests/UAI.ZeroVP.Tests/Controllers/TodosControllerTests.cs` | modify | R5 |
| `tests/UAI.ZeroVP.Tests/Performance/PerformanceProfilingTests.cs` | modify (call site only) | R1 (consequence) |
| `tests/UAI.ZeroVP.Tests/Data/InMemoryTodoRepositoryTests.cs` | modify | R5 |
| `tests/UAI.ZeroVP.Tests/Data/JsonFileTodoRepositoryTests.cs` | modify | R5 |
| `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` | add | R1-R5 |

## Commits

| Commit | Message |
|---|---|
| `bf693a1` | `feat(#81): Add priority filter to GET /api/todos` |
| `3e20785` | `test(#81): Cover priority filter and invalid values` |

## Tests added or changed

New tests: 11 test methods, 12 test cases (the theory has 2 cases).

- `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` (new): `GetAll_WithPriorityHigh_ReturnsOnlyHighPriorityTodos`, `GetAll_WithoutPriority_ReturnsTodosOfAllPriorities`, `GetAll_WithPriorityUserIdAndIsCompleted_CombinesFilters`, `GetAll_PriorityWithoutMatches_ReturnsEmptyList`, `GetAll_InvalidPriority_ReturnsValidationProblemDetails` (`Urgent`, `5`)
- `tests/UAI.ZeroVP.Tests/Controllers/TodosControllerTests.cs`: new `GetAll_WithPriority_ReturnsOnlyMatchingTodos`; existing `GetAll_EmptyRepository_ReturnsOkWithEmptyList` gets `priority: null` at the call site (assertions unchanged)
- `tests/UAI.ZeroVP.Tests/Data/InMemoryTodoRepositoryTests.cs`: `GetAllAsync_FilterByPriority_ReturnsOnlyItemsWithThatPriority`, `GetAllAsync_PriorityAndOtherFilters_CombinesFilters`, `GetAllAsync_PriorityWithoutMatches_ReturnsEmptyList` (and the private helper `CreatePriorityItem`)
- `tests/UAI.ZeroVP.Tests/Data/JsonFileTodoRepositoryTests.cs`: `GetAllAsync_FilterByPriority_ReturnsOnlyItemsWithThatPriority`, `GetAllAsync_PriorityWithoutMatches_ReturnsEmptyList` (and the private helper `CreatePriorityItem`), using the existing isolated `_tempFilePath`
- `tests/UAI.ZeroVP.Tests/Performance/PerformanceProfilingTests.cs`: call site `GetAll(null, null, null, ct)` only

## Deviations from the plan

- None. Two small choices within the plan: (1) the controller passes `priority` positionally (`isCompleted, NormalizeUserId(userId), priority, cancellationToken`), which is one of the two options the plan allowed; (2) in `GetAll_InvalidPriority_ReturnsValidationProblemDetails` the `errors` key `priority` is matched case-insensitively, because the plan does not say whether ProblemDetails serialization changes the casing of the key.

## Notes

- Per the instructions, `dotnet build` and `dotnet test` were not run. `dotnet format whitespace --folder` was run on the new file only; it is UTF-8 with BOM and CRLF.
- Expected failure until stage 5: `OpenApiContractTests.GeneratedOpenApi_MatchesCommittedSpecification` should fail, because `docs/openapi.json` is not updated yet (the plan's Risks section explains this; docs belong to stage 5). The XML comment texts in `TodosController.GetAll` match the plan word for word, so the planned `docs/openapi.json` strings still apply.
- If `priority=5` turns out to be accepted (200 instead of 400), the plan's fallback is to add `[EnumDataType(typeof(TodoPriority), ErrorMessage = "Priority must be Low, Normal or High.")]` to the controller parameter.
- No test doubles implement `ITodoRepository` (checked), so only the two repositories needed the signature change.
