# Plan: #80 Demo: Add a priority filter to the list_todos MCP tool

Status: ready
Task ID: none in the issue title; issue number used per SOUL.md section 7 (commit scope `#80`, for example `feat(#80): Add priority filter to list_todos MCP tool`)
Branch: feat/t3-80-mcp-priority-filter

## Goal

MCP clients can call `list_todos` with an optional `priority` argument (`Low`, `Normal`, `High`) to get only todos with that priority, combinable with the existing filters, while the REST API stays unchanged.

## Requirements

- R1: `list_todos` accepts a new optional argument `priority` with the values `Low`, `Normal`, `High`.
- R2: When `priority` is omitted or `null`, todos of all priorities are returned (current behavior unchanged).
- R3: `priority` can be combined with `isCompleted` and `userId`; all supplied filters must match (logical AND).
- R4: An unknown priority value is rejected with a tool error whose message contains `INVALID_ARGUMENT`.
- R5: The REST API contract stays unchanged (no change to `TodosController`, DTOs or `docs/OpenAPI.md`).
- R6: `docs/mcp.md` documents the new argument in the `list_todos` contract table and with an example.

## Acceptance criteria

- AC1: `list_todos` with `priority` returns only todos with that priority (verified by: `ListTodos_WithPriority_ReturnsExactMatchingTodos` cases with only `priority`)
- AC2: Omitting `priority` keeps the current behavior (verified by: existing `ListTodos_ReturnsExactMatchingTodos`, unchanged, and new `ListTodos_NullPriority_ReturnsAllTodos`)
- AC3: Combined filters work together (verified by: `ListTodos_WithPriority_ReturnsExactMatchingTodos` cases combining `priority` with `isCompleted` and/or `userId`)
- AC4: An invalid priority produces `INVALID_ARGUMENT` (verified by: `ListTodos_InvalidPriority_ReturnsInvalidArgument`)
- AC5: Tests cover success and failure cases (verified by: the tests in the **Tests** table; `dotnet test` passes)
- AC6: `docs/mcp.md` documents the new argument (verified by: Manual check: `docs/mcp.md`, section `### list_todos`, has a `priority` row in the argument table, an example with `priority`, the "all supplied filters must match" rule, and the `INVALID_ARGUMENT` meaning in "Results and Errors" includes an unknown priority)
- AC7: REST API unchanged (verified by: Manual check: the diff contains no change in `src/UAI.ZeroVP.API/Controllers/`, `src/UAI.ZeroVP.DTO/`, `src/UAI.ZeroVP.Data/` or `docs/OpenAPI.md`; all existing REST tests still pass)

## Assumptions

- **Parameter type is `string?`, not `TodoPriority?`.** With an enum parameter the MCP SDK would reject unknown values during argument binding, without the required `INVALID_ARGUMENT` prefix. A `string?` parameter validated in the tool guarantees the `INVALID_ARGUMENT:` message, following the pattern of `get_todo` (`id` is a `string` parsed with `Guid.TryParse` and rejected with `INVALID_ARGUMENT:`). The allowed values are listed in the parameter `[Description]`.
- **Accepted values:** the value is trimmed (consistent with `userId`) and matched case-insensitively against the names of `TodoPriority` (`Enum.GetNames<TodoPriority>()` with `StringComparison.OrdinalIgnoreCase`), consistent with the REST API, whose `JsonStringEnumConverter` reads enum names case-insensitively. Everything else is an unknown value and rejected: empty or whitespace-only strings, numeric strings such as `"1"` or `"5"`, comma-separated combinations such as `"Low,High"`, and other names. Do not use plain `Enum.TryParse`, because it accepts numeric strings and comma-separated values.
- **Filtering happens in the MCP tool, not in the repository.** `ITodoRepository.GetAllAsync` has no priority parameter (`src/UAI.ZeroVP.Data/Abstractions/ITodoRepository.cs`). The tool applies `.Where(item => item.Priority == parsedPriority)` to the repository result before mapping to DTOs. This keeps `ITodoRepository`, both repository implementations and the REST API unchanged (minimal change, R5) and keeps the repository ordering. The dataset is already loaded completely by `GetAllAsync` today, so there is no behavioral or performance difference worth a contract change.
- **Validation order:** `priority` is validated before the repository call, next to the existing `userId` check, so an invalid argument never reaches storage.
- **Existing test change:** `Discovery_ListTodosSchemaHasOnlyOptionalFilters` asserts that the schema has exactly `isCompleted` and `userId`. The issue explicitly adds a new argument, so this expectation must change to `isCompleted`, `priority`, `userId` (SOUL.md section 6 allows it when "the issue explicitly changes the tested behavior"). The test keeps checking that all filters are optional. This is not a weakening: it gains one assertion (`priority` is a `string`).
- **Documentation scope:** the issue asks only for `docs/mcp.md`. Historical verification records in `docs/mcp.md` (Appendix A, "Documentation Verification (T3-28)") describe past runs and are not changed. `README.md`, `README.cs.md` and `docs/OpenAPI.md` are not changed, because neither the REST API nor setup changes.

## Affected files

| File | Layer | Change | Reason | Covers |
|---|---|---|---|---|
| `src/UAI.ZeroVP.API/Mcp/TodoTools.cs` | API | modify | In `ListTodos`: add parameter `string? priority = null` after `userId` and before `cancellationToken`, with `[Description("Optional priority: Low, Normal or High (case-insensitive). Omit or use null for all priorities. Other values are invalid.")]`. If `priority` is not null, match the trimmed value case-insensitively against `Enum.GetNames<TodoPriority>()`; on no match throw `new McpException("INVALID_ARGUMENT: priority must be Low, Normal or High.")`; on a match get the value with `Enum.Parse<TodoPriority>(name)`. A small `private static` helper (for example `TryParsePriority(string value, out TodoPriority priority)`) is acceptable. After `GetAllAsync`, filter with `.Where(item => parsedPriority is null \|\| item.Priority == parsedPriority)` before `.Select(item => item.ToDto())`. Update the tool `[Description]` from "Both filters must match when supplied together." to "All supplied filters must match." and the `<summary>` to "Lists todos using optional completion, user and priority filters." Keep the wrapping style (one argument per line), the `CancellationToken` pass-through and the read-only annotations. `using UAI.ZeroVP.DTO;` is already present. | R1, R2, R3, R4 |
| `tests/UAI.ZeroVP.Tests/Integration/Mcp/McpProtocolTests.cs` | tests | modify | Update the discovery schema expectation and add the new list_todos tests listed below, in the `list_todos` region, using the existing helpers `ReadTodos`, `CallExpectingRejectionAsync`, `SchemaTypes`, `RequiredParameters` and the seeded `McpTestData`. | R1–R4 |

No change to `McpTestData.cs`: it already seeds priorities as `(TodoPriority)(n % 3)` per group, so all three priorities appear in every user/completion combination.

## Tests

All tests are MCP integration tests in `tests/UAI.ZeroVP.Tests/Integration/Mcp/McpProtocolTests.cs` (shared `McpServerFixture`, isolated temporary JSON storage). Follow the structure of the existing tests in that file.

| Test file | Test name | Type | Covers |
|---|---|---|---|
| `tests/UAI.ZeroVP.Tests/Integration/Mcp/McpProtocolTests.cs` | `Discovery_ListTodosSchemaHasOnlyOptionalFilters` (modify existing): expected property names `new[] { "isCompleted", "priority", "userId" }`; add `Assert.Contains("string", SchemaTypes(properties["priority"]!));`; `Assert.Empty(RequiredParameters(schema))` stays; update the comment "Both filters are optional." to "All filters are optional." | success | AC1, AC2 |
| `tests/UAI.ZeroVP.Tests/Integration/Mcp/McpProtocolTests.cs` | `ListTodos_WithPriority_ReturnsExactMatchingTodos` (new `[Theory]`, parameters `bool? isCompleted, string? userId, string priority, int expectedCount`; same pattern as `ListTodos_ReturnsExactMatchingTodos`: build the arguments dictionary with only supplied filters plus `["priority"] = priority`; expected list from `McpTestData.Todos` filtered by `isCompleted`, `userId` and `t.Priority == Enum.Parse<TodoPriority>(priority, ignoreCase: true)`; assert hardcoded count and exact content ordered by `Id`). Cases, with counts computed from the seed data: `(null, null, "Low", 32)`, `(null, null, "Normal", 35)`, `(null, null, "High", 33)`, `(null, null, "high", 33)` (case-insensitive), `(null, McpTestData.UserA, "High", 13)`, `(false, null, "Low", 17)`, `(true, McpTestData.UserA, "High", 7)` | success | AC1, AC3 |
| `tests/UAI.ZeroVP.Tests/Integration/Mcp/McpProtocolTests.cs` | `ListTodos_NullPriority_ReturnsAllTodos` (new `[Fact]`): call with `new Dictionary<string, object?> { ["priority"] = null }`, assert 100 todos and exact content equals all `McpTestData.Todos` mapped with `ToExpectedDto`, ordered by `Id` | success | AC2 |
| `tests/UAI.ZeroVP.Tests/Integration/Mcp/McpProtocolTests.cs` | `ListTodos_InvalidPriority_ReturnsInvalidArgument` (new `[Theory]`, `string priority`): `[InlineData("Urgent")]`, `[InlineData("")]`, `[InlineData("   ")]`, `[InlineData("1")]`, `[InlineData("5")]`, `[InlineData("Low,High")]`; call via `CallExpectingRejectionAsync("list_todos", ...)` and `Assert.Contains("INVALID_ARGUMENT", message)` | failure | AC4 |
| `tests/UAI.ZeroVP.Tests/Integration/Mcp/McpProtocolTests.cs` | `ListTodos_InvalidPriorityWithValidFilters_ReturnsInvalidArgument` (new `[Fact]`): `isCompleted = true`, `userId = McpTestData.UserA`, `priority = "Urgent"`; assert `INVALID_ARGUMENT` (an invalid priority is rejected even when the other filters are valid) | failure | AC3, AC4 |

Expected counts (seed: `Priority = (TodoPriority)(n % 3)`, `Low = 0`, `Normal = 1`, `High = 2`; groups a and b have n = 1..40 with n = 1..20 completed, group c has n = 1..20 with n = 1..10 completed):

- Low: 13 + 13 + 6 = 32; Normal: 14 + 14 + 7 = 35; High: 13 + 13 + 7 = 33 (sum 100).
- user-a High: 13. user-a completed High (n = 2, 5, 8, 11, 14, 17, 20): 7.
- Incomplete Low: user-a 7 (n = 21..39 step 3) + user-b 7 + no user 3 (n = 12, 15, 18) = 17.

The existing `ListTodos_ReturnsExactMatchingTodos` stays unchanged and proves that omitting `priority` keeps the current behavior.

## Public contract changes

- MCP tool `list_todos`: new optional input argument `priority` (JSON schema type string or null; allowed values `Low`, `Normal`, `High`, case-insensitive; omitted or null = no filter). Unknown values produce a tool error with `INVALID_ARGUMENT`. Output shape unchanged.
- REST API, DTOs, `ITodoRepository` and configuration: no change.

## Documentation impact

| File | Change |
|---|---|
| `docs/mcp.md` | In `### list_todos`: add a row to the argument table: `` `priority` \| string or null \| No \| `Low`, `Normal` or `High`, case-insensitive. Omit or use null to include all priorities. `` Add a sentence that any other value (including empty strings and numbers as text) is rejected with `INVALID_ARGUMENT`. Replace "When both filters are supplied, todos must match both." with "When several filters are supplied, todos must match all of them." Extend the example arguments with `"priority": "High"` (or add a second example), for example `{ "isCompleted": false, "userId": "user-a", "priority": "High" }`. In "Results and Errors", change the `INVALID_ARGUMENT` meaning to "Invalid GUID, empty user filter or unknown priority." Leave Appendix A and "Documentation Verification (T3-28)" unchanged (historical records). |

`README.md`, `README.cs.md`, `docs/OpenAPI.md`: no change (REST API and setup unchanged).

## Implementation order

1. Modify `src/UAI.ZeroVP.API/Mcp/TodoTools.cs`: add the `priority` parameter, validation with `INVALID_ARGUMENT`, in-tool filtering and updated descriptions. Commit `feat(#80): Add priority filter to list_todos MCP tool`.
2. Modify `tests/UAI.ZeroVP.Tests/Integration/Mcp/McpProtocolTests.cs`: update the discovery schema test and add the new tests. Commit `test(#80): Cover list_todos priority filter and invalid values`.
3. QA: `dotnet build UAI.ZeroVP.sln --configuration Release`, `dotnet test UAI.ZeroVP.sln --configuration Release`, `git diff --check`.
4. Release stage: update `docs/mcp.md` as described. Commit `docs(#80): Document list_todos priority filter in mcp.md`.

## Risks

- The SDK may generate a different schema for a nullable string parameter (for example `["string","null"]`); the discovery test uses `SchemaTypes(...)` with `Assert.Contains("string", ...)`, which handles both forms.
- The MCP SDK might bind a JSON `null` argument for `priority` differently from an omitted one; `ListTodos_NullPriority_ReturnsAllTodos` verifies that `null` behaves as "no filter".
- `TodoTools.cs` and `McpProtocolTests.cs` must keep UTF-8 with BOM and CRLF line endings (SOUL.md section 5). `McpProtocolTests.cs` has no trailing newline at the end today and an oddly indented `// ---- data` comment; do not reformat unrelated lines.
- `Enum.TryParse` would accept `"1"` and `"Low,High"`; the plan requires a name match to avoid this. The invalid-value theory covers these cases.

## Out of scope

- Any change to the REST API: `TodosController`, `GET /api/todos` query parameters, DTOs, `docs/OpenAPI.md`, `README.md`, `README.cs.md`.
- Changing `ITodoRepository.GetAllAsync` or the repository implementations.
- New MCP tools, write tools, changes to `get_todo`, pagination or sorting changes.
- Changes to `McpTestData.cs`, `McpServerFixture.cs` or other test infrastructure.
- Rewriting the historical verification sections in `docs/mcp.md`, `tests/README.md` and `docs/architecture.md`.
- New NuGet packages.
