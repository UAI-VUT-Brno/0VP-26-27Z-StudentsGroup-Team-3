## Changes

- Added an optional `priority` query parameter (`Low`, `Normal`, `High`) to `GET /api/todos`; omitting it returns todos of all priorities as before.
- The `priority` filter combines with the existing `isCompleted` and `userId` filters; a filter without matches returns 200 with an empty list.
- An invalid priority value (for example `Urgent` or `5`) returns 400 with `ValidationProblemDetails` and a `priority` error.
- `ITodoRepository.GetAllAsync` gained a priority filter, implemented in both `InMemoryTodoRepository` and `JsonFileTodoRepository`.
- Added tests for the repositories, the controller and the HTTP endpoint. The invalid-priority integration test expects the content type `application/json`, not `application/problem+json`, because `TodosController` has a class-level `[Produces("application/json")]`.
- Updated `docs/openapi.json`, `docs/OpenAPI.md` (new "Priority Filtering" section), `README.md` and `README.cs.md`.

## Verification

- Release build passed.
- All 168 tests passed (12 new).
- First run passed: no; repair cycles: 1.
- `git diff --check` passed for the full branch.

Closes #81

🤖 Generated with [Claude Code](https://claude.com/claude-code)
