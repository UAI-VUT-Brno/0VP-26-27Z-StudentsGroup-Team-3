# QA: exact-candidate verification and bounded repair

Read `SOUL.md`, `issue.json`, `manifest.json`, `plan.md`, `implementation.md`, `docs.md` as appropriate to the stage. Stop when a required file or identity is missing. The plan is not a substitute for the original issue. Independently read the original scope and compare each acceptance criterion against full candidate files and tests; do not adopt a planner's omitted requirement as intentional. Escalate ambiguity to the owner rather than inventing a resolution.

## Baseline and final QA

Run `python scripts/workflow_gate.py baseline --run <run>` before implementation. The trusted base must be clean and its SHA must match the manifest. The helper captures SDK, NuGet restore/audit, fresh Release rebuild, full test/TRX logs and warning multiset. If this fails, stop; do not use historical warnings or test counts.

After release has documented the actual code, regenerated OpenAPI if needed, and committed all listed changes, run `python scripts/workflow_gate.py verify --run <run>`. It creates a new attempt and invalidates earlier PASS evidence. It requires actual zero exit codes, complete nonempty TRX counts, no skipped/failed tests, runtime OpenAPI contract test and no new warnings relative to baseline (including warnings in unchanged files). A candidate or docs change after verification invalidates the result. Do not overwrite or handwrite `manifest.json`, `candidate.json`, `verification.json`, logs or TRX.

## Coverage matrix

Read the current `candidate.json` verbatim. From `manifest.json.criteria` (derived from the original issue) produce `<run>/<attempt>/coverage.json` with this exact schema:

```json
{
  "identity": {"run_id":"...","attempt":"attempt-1","base_sha":"...","candidate_sha":"...","rules_sha":"...","issue_sha":"...","docs_sha":"...","openapi_sha":"..."},
  "status": "passed",
  "criteria": [
    {"id":"AC1","text":"exact original checklist text","status":"covered","evidence":["src/...:line","ActualTestName — passed in current TRX"]}
  ]
}
```

All original criteria must appear exactly once, with exact text. Evidence must support each criterion: full source, actual executed tests, docs and other required runtime evidence. Check original requirements outside the checklist as well; a missing or materially narrowed requirement is a blocker. If any row is unresolved or verification did not pass, write status `failed`, use `unresolved` for that row with reason, and stop rather than invent evidence. Never claim a platform or integration run from static inspection. The independent reviewer repeats the original-issue assessment separately.

## Repair loop

On a failed verification, record the exact error code, file/line or test name and expected/actual result. Read the underlying source, establish root cause, and apply the smallest fix to `src/` or `tests/` only. Never remove/skip/relax tests, suppress warnings, change CI or rules, install dependencies, or modify public behavior outside the issue. New warnings in unchanged files are new if absent from the verified baseline; changed-file location does not classify warnings. If diagnostics are environmental, ambiguous, out of scope, or repeat twice, stop. Maximum four total final-QA attempts, three repairs. A repair invalidates the prior candidate and all evidence; leave explicit paths uncommitted. The orchestrator checks repair scope and exact paths, then release commits the repairs separately. Return to the release documentation stage, regenerate any changed contract artifact, commit clean candidate, and rerun full verification. Do not merely rerun a subset of tests.

## Human-readable report

Write `<run>/qa-report.md` with original issue, `Status: passed | failed`, run/base/candidate/attempt/rules identity, SDK, actual exit codes, total/executed/passed/failed/skipped counts and TRX locations, baseline/new warnings, diagnoses, explicit repair paths, remaining failures and coverage file path. On failure mark missing results as unavailable, never zero or passed by assumption. Only the helper's current successful verification plus complete independent original-issue coverage can yield passed. No publication or commit by QA.
