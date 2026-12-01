## Changes

- Add an optional `priority` argument (`Low`, `Normal`, `High`, case-insensitive) to the `list_todos` MCP tool; omitting it or passing `null` returns todos of all priorities as before.
- The `priority` filter combines with the existing `isCompleted` and `userId` filters; all supplied filters must match.
- Unknown priority values (empty or whitespace-only strings, numbers as text, combined values) are rejected with an `INVALID_ARGUMENT` tool error before storage is queried.
- The REST API, DTOs and repositories are unchanged.
- Cover the priority filter, the `null` value, combined filters and invalid values with MCP integration tests, and update the `list_todos` discovery schema test.
- Document the new argument, its validation and a combined-filter example in `docs/mcp.md`.

## Verification

- Release build passed.
- All 171 tests passed (15 new).
- First run passed: yes; repair cycles: 0.
- `git diff --check` passed for the full branch.

Closes #80

🤖 Generated with [Claude Code](https://claude.com/claude-code)
