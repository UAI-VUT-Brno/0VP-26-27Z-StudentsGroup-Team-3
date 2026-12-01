Status: done

# Pull request: #81 Demo: Add a priority filter to GET /api/todos

Publication: pull request created
Base: main
Head: feat/t3-81-todo-priority-filter
Remote branch: origin/feat/t3-81-todo-priority-filter at 9986e37
Pull request created: yes
Number: 83
URL: https://github.com/UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3/pull/83

## Commits

| Commit | Message |
|---|---|
| `bf693a1` | `feat(#81): Add priority filter to GET /api/todos` |
| `3e20785` | `test(#81): Cover priority filter and invalid values` |
| `55c8fb3` | `fix(#81): Expect application/json for invalid priority responses` |
| `9986e37` | `docs(#81): Document priority filter for GET /api/todos` |

## Failed step

None

## Notes

- Before the commits, the working tree held only files listed in `qa-report.md` (repairs) and `docs.md`. Files were staged by explicit path, and `git diff --cached --check` passed before each commit.
- After the commits the working tree was clean. `git diff --check` and `git diff --check origin/main...HEAD` (after `git fetch origin main`) passed.
- No `Co-Authored-By` or other trailers were added to the commits (SOUL.md section 7).
- `git push -u origin feat/t3-81-todo-priority-filter` created the new remote branch (exit 0). `git ls-remote` shows `9986e37`, which matches local HEAD.
- `gh pr create` returned the URL above (exit 0). The PR body is in `pr-body.md`. The PR was not merged.
