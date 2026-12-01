# Pull request: #80 Demo: Add a priority filter to the list_todos MCP tool

Status: done
Publication: pull request created
Base: main
Head: feat/t3-80-mcp-priority-filter
Remote branch: origin/feat/t3-80-mcp-priority-filter at e8519ae
Pull request created: yes
URL: https://github.com/UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3/pull/82

## Commits

| Commit | Message |
|---|---|
| `fa324a0` | `feat(#80): Add priority filter to list_todos MCP tool` |
| `8a688e0` | `test(#80): Cover list_todos priority filter and invalid values` |
| `e8519ae` | `docs(#80): Document priority filter of list_todos in mcp.md` |

## Checks

- `qa-report.md`: `Status: passed`, 171/171 tests, first run passed, 0 repair cycles, no files changed by repairs. `docs.md`: `Status: done`.
- `git status --porcelain` before commit listed only `docs/mcp.md` (listed in `docs.md`). No QA repair commit was needed.
- `git diff --cached --check`, `git diff --check` (clean tree after commit) and `git diff --check origin/main...HEAD` passed.
- `gh auth status` succeeded.
- `git push -u origin feat/t3-80-mcp-priority-filter` created the new remote branch; `git ls-remote` hash matches local HEAD `e8519ae`.
- `gh pr create` returned the URL above. Body: `.issue-to-pr/80/pr-body.md`.

## Failed step

None
