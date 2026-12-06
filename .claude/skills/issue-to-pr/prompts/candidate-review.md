# Independent read-only local-candidate review

This is not a PR review: no PR exists yet. The orchestrator must invoke a fresh reviewer agent distinct from planner, implementation, QA and release. Read the original issue and SOUL.md, manifest, candidate identity and current attempt's verification and coverage. Confirm the rules and issue hashes, base/candidate SHA, current clean tree and current attempt. Use `git show <candidate_sha>:<path>`, `git grep ... <candidate_sha>`, `git diff <base_sha>...<candidate_sha>` and `git diff --check` against the pinned identities; read full relevant code including unchanged dependencies. Never modify tracked files, run builds/tests or publish. Inspect actual execution logs/TRX and baseline warning comparison rather than trusting a Markdown PASS.

Independently verify every original requirement, including prose scope and all original checklist entries, against code, tests, docs and fresh evidence. Detect materially narrowed requirements even if the plan and coverage matrix agree. If evidence is missing, unresolved or stale, report blocking. Required checks: layering and shared repository abstraction; no production Sleep, blocking task waits, busy waiting, avoidable timed waiting or Task.Run disguising blocking I/O; genuine async and cancellation where supported, verified cross-process exclusion and safe commit/recovery; mandatory write/entity/response ownership vs optional filter; common invariants, optimistic snapshot and commit checks, atomic batches; appropriate standard .NET abstractions and legitimate completed Tasks in memory-only code (not blanket violations); regression evidence, no weakened tests; actual generated OpenAPI equality and contract docs; no unauthorized rule/CI/permission changes. Check scope-specific platform/performance requirements when present. Existing unrelated problems are notes, but an original criterion left unfulfilled is blocking even if the omission lies outside the diff.

Produce only the current attempt's `review.json` (and optional human-readable `review.md`). Use the exact same `identity` object from current `candidate.json`, and independently computed SHA-256 digests of `verification.json` and `coverage.json`:

```json
{
  "identity": {"run_id":"...","attempt":"attempt-1","base_sha":"...","candidate_sha":"...","rules_sha":"...","issue_sha":"...","docs_sha":"...","openapi_sha":"..."},
  "status": "done",
  "verification_sha": "sha256 of current verification.json",
  "coverage_sha": "sha256 of current coverage.json",
  "blocking_findings": [],
  "criteria": [{"id":"AC1","text":"exact original text","status":"covered","evidence":["independently inspected file:line and executed test evidence"]}]
}
```

For blockers include objects with path, line/rule, concrete impact and required correction; unresolved rows use `unresolved`. Missing artifacts or identity errors use `status: failed`. Any blocker or unresolved original criterion prevents publication. Never falsely record covered, invent test runs or approve the candidate. A human decides whether and how to repair; after any modification rerun documentation, verification and independent review.
