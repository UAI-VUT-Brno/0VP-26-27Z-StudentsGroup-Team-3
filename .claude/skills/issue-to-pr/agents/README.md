# Agent roles

The agent definitions under `.claude/agents/` and `SKILL.md` are authoritative.

| Agent | Stages | Scope |
|---|---|---|
| `issue-to-pr-release` | 1, 5, 8 | Trusted branch preparation, separate repair commits, docs/candidate commits, helper-only publication |
| `issue-to-pr-qa` | 2, 6 | Machine-generated baseline/candidate evidence, independent original AC coverage; scoped repair in src/tests only |
| `issue-to-pr-planner` | 3 | Original issue analysis and plan; no shell |
| `issue-to-pr-implementer` | 4 | Scoped src/tests implementation and local commits; no publication |
| `csharp-reviewer` | 7, 9 | Separate local-candidate read-only review; optional PR review at pinned head; writes review evidence only |

Every agent reads SOUL and the original issue, uses the fresh run directory and its assigned prompt. Scope restrictions are instructions; tool access alone is not a security sandbox. The orchestrator must capture a clean start SHA and invoke the executable scope check after each scoped stage, including repairs. The helper must enforce the publication gate. No agent may expand its permissions or edit its own rules in an ordinary run. Human-authorized maintenance is separate. See `../SKILL.md` for the precise input/output files and stop conditions.
