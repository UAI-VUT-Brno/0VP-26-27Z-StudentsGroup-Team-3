# Documentation: #80 Demo: Add a priority filter to the list_todos MCP tool

Status: done

## Changed files

- `docs/mcp.md`: In `### list_todos`, added a `priority` row to the argument table (string or null, optional, `Low`, `Normal` or `High`, case-insensitive, omit or null for all priorities). Added a paragraph saying that priority values are trimmed and matched case-insensitively, and that any other value is rejected with `INVALID_ARGUMENT`, including empty or whitespace-only strings, numbers as text and combined values. Replaced "When both filters are supplied, todos must match both." with "When several filters are supplied, todos must match all of them." Added a second example with `"priority": "High"` combined with `isCompleted` and `userId`. In "Results and Errors", changed the `INVALID_ARGUMENT` meaning to "Invalid GUID, empty user filter or unknown priority."

## Not changed

- `README.md`, `README.cs.md`, `docs/OpenAPI.md`: the REST API and setup are unchanged. Only `src/UAI.ZeroVP.API/Mcp/TodoTools.cs` changed in production code.
- `docs/mcp.md` "Verification", "Documentation Verification (T3-28)" and Appendix A: these are historical verification records and stay as they are, as the plan says.

## Checks

- The documented behavior was checked against `src/UAI.ZeroVP.API/Mcp/TodoTools.cs` (`ListTodos`, `TryParsePriority`).
- `git diff --check` passed.
- Line endings were kept: the index stores LF and the working tree has CRLF through `core.autocrlf`, as before.
- Nothing was committed. Stage 6 commits `docs/mcp.md`.
