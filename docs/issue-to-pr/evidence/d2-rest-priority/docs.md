Status: done

# Documentation: #81 Demo: Add a priority filter to GET /api/todos

## Changed files

- `docs/openapi.json`: updated the `get` operation of `/api/todos` with exactly the three changes recorded in `qa-report.md` (exact difference): new `summary` ("Returns a list of todos, optionally filtered by completion status, user and priority."), `description` starting "All filters..." instead of "Both filters..." (rest and `\r\n` separators unchanged), and a third query parameter `priority` after `userId` with schema `#/components/schemas/TodoPriority`. Nothing else changed; working-tree CRLF and 2-space indentation are preserved, and the JSON parses.
- `docs/OpenAPI.md`: new section "Priority Filtering" (after "User Identification and \"My Tasks\" Filtering", before "Optimistic Concurrency Control") with a request/result table (`priority=High`, combined with `isCompleted`, combined with `userId` and `isCompleted`). It also covers: the values `Low`/`Normal`/`High`, that omitting the parameter returns all priorities, that filters combine, that no match returns 200 with an empty array, and that ordering is unchanged. It states that an invalid value (`priority=Urgent`) returns 400 `ValidationProblemDetails` with content type `application/json` and a `priority` validation error. The "Invalid Query Values" bullet now lists `priority=Urgent` as a second example. The endpoint table is unchanged.
- `README.md`: endpoint table row for `GET /api/todos` now lists the `?priority=Low|Normal|High` filter.
- `README.cs.md`: the same change in Czech.

## Notes

- Only behavior that is covered by the code and tests is described. Case-insensitive enum names, numeric values and an empty `priority=` are not documented because no test verifies them.
- `git diff --check` passed. Nothing was committed. `src/` and `tests/` were not edited. The uncommitted QA repair in `tests/UAI.ZeroVP.Tests/Integration/PriorityTodoApiTests.cs` is unchanged.
- `docs/openapi.json` was edited by hand because this stage does not run `dotnet`. QA must rerun the tests to confirm that `OpenApiContractTests.GeneratedOpenApi_MatchesCommittedSpecification` passes before publishing.
