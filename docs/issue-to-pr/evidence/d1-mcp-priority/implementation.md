# Implementation: #80 Demo: Add a priority filter to the list_todos MCP tool

Status: done
Branch: feat/t3-80-mcp-priority-filter

## Changed files

| File | Change | Covers |
|---|---|---|
| `src/UAI.ZeroVP.API/Mcp/TodoTools.cs` | modify | R1, R2, R3, R4 |
| `tests/UAI.ZeroVP.Tests/Integration/Mcp/McpProtocolTests.cs` | modify | R1, R2, R3, R4 |

## Commits

| Commit | Message |
|---|---|
| `fa324a0` | `feat(#80): Add priority filter to list_todos MCP tool` |
| `8a688e0` | `test(#80): Cover list_todos priority filter and invalid values` |

## Tests added or changed

- `tests/UAI.ZeroVP.Tests/Integration/Mcp/McpProtocolTests.cs`: `Discovery_ListTodosSchemaHasOnlyOptionalFilters` (modified: expects `isCompleted`, `priority`, `userId`; asserts `priority` is a string), `ListTodos_WithPriority_ReturnsExactMatchingTodos` (new theory, 7 cases), `ListTodos_NullPriority_ReturnsAllTodos` (new), `ListTodos_InvalidPriority_ReturnsInvalidArgument` (new theory, 6 cases), `ListTodos_InvalidPriorityWithValidFilters_ReturnsInvalidArgument` (new)

## Deviations from the plan

- None. The existing discovery schema test was updated as planned, because the issue explicitly adds the `priority` argument.

## Notes

- `priority` is a `string?` parameter, validated in the tool by a private `TryParsePriority` helper: the trimmed value is matched case-insensitively against `Enum.GetNames<TodoPriority>()`. Numeric strings, comma-separated values, empty and whitespace-only strings are rejected with `INVALID_ARGUMENT: priority must be Low, Normal or High.` before the repository is called.
- Filtering is applied in the tool after `GetAllAsync`, so `ITodoRepository`, the repositories, DTOs and the REST API are unchanged.
- `McpProtocolTests.cs` is UTF-8 without BOM and has no final newline. I kept both as they were, as SOUL.md section 5 requires, and did not reformat any unrelated lines. `TodoTools.cs` keeps its BOM. Both files keep CRLF line endings.
- I did not run `dotnet format`, because no new files were created. `git diff --cached --check` passed for both commits. I did not run a build or tests; that is the QA stage.
- Risk for QA: the SDK has to bind a JSON `null` for `priority` as "no filter". `ListTodos_NullPriority_ReturnsAllTodos` checks this.
- `docs/mcp.md` is not changed yet; stage 5 updates it.
