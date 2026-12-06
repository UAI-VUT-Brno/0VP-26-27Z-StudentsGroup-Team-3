# Prompt library

| Prompt | Agent | Purpose |
|---|---|---|
| `planner.md` | Planner | Original issue decomposition |
| `implementer.md` | Implementer | Scoped layered implementation and tests |
| `diagnostic-repair.md` | QA | Verified baseline, exact-candidate verification, AC coverage, bounded repair |
| `pr-generator.md` | Release | Trusted branch, documentation and clean candidate, helper-only publication |
| `candidate-review.md` | C# reviewer | Mandatory separate read-only review before publication |

The existing post-PR reviewer uses `../../review-pr/prompts/review.md`. See the skill for authoritative ordering and artifacts.
