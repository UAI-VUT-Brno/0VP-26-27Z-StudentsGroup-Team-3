# OVP-T3-33 — Application corrective hardening: verification report

The application hardening started from `8ee6edc` (172 passing tests). Implementation and verification were committed as `072c4a2` and `121dcb9`. The final local Release verification on 2026-12-06 passed all 189 tests. The results below describe T3-33; they do not establish the outcome of subsequent CI or review.

## Decisions and constraints

JSON persistence uses a process-wide asynchronous gate and an exclusive file handle for the complete transaction. Recognized sharing conflicts are retried with a single cancellable `Task.Delay` call site, at most 50 ms per interval within a 10-second acquisition budget. File opening, metadata operations, atomic rename and in-memory parsing remain synchronous where appropriate. There is no production `Thread.Sleep`, blanket I/O retry, blocking task wait or `Task.Run` workaround.

Todo ownership (`UserId`) is mandatory. Legacy records without valid owners are rejected without overwriting the original data; migration must be explicit. Version checks bind the request to its snapshot and are repeated atomically in the repository. Startup recovery copies corrupt JSON before replacement. REST error responses default to `application/problem+json`; OpenAPI documents canonical media types. The existing due-date feature scope is unchanged.

## Implementation and verification by area

| Area | Status at T3-33 | Evidence / limitations |
|---|---|---|
| Asynchronous JSON persistence | Corrected | Async JSON operations and lazy initialization; no Sleep, one bounded asynchronous delay; Windows and Docker tests passed. |
| File-lock error classification | Corrected / targeted verification | Recognized sharing conflicts only; timeout retains cause; direct read distinguishes FileNotFoundException. Invalid lock path propagates an I/O or access failure without changing the store. |
| Cancellation | Corrected / targeted verification | Cancellable gate and I/O; pre-cancel, held-file-lock cancellation and cancellation during recovery verified. Not every possible cancellation boundary was separately injected. |
| Corruption recovery and atomic replacement | Corrected in source, partially verified | Backup precedes replacement; syntax-only startup recovery; domain errors fail closed. Cancellation during recovery preserves original and backup; Windows failed atomic replacement preserves the previous valid store and caller version. Separate backup-copy failure and recovery-specific replacement failure injections are not evidenced. Atomic replacement is not power-loss durability. |
| Optimistic concurrency | Corrected | Snapshot/client version comparison, repository-side atomic check and interleaving regressions; stale HTTP 409 verified across processes/containers. |
| Domain validation and ownership | Corrected | Shared validation, required owner, seed and mapping updates; invalid write/import cases and owner REST tests pass in suite. Legacy data must be migrated explicitly offline if needed. |
| Cross-process consistency and batch writes | Partially verified | Windows 7/7, including synchronized same-version updates (one 200, one 409), exact winning state, 40 creations and 41 records. Docker 60 writes, exact records and 65-item restart persistence. Repository duplicate-ID batch rejection tested; separate-process batch-failure injection not evidenced. |
| Initialization and health | Corrected / documented | First-access initialization; health is liveness only; no readiness endpoint added. |
| REST response media types | Corrected / verified | Removal of controller-wide JSON response override; regression verifies default REST success and error media types (200, 400, 404, 409, 415). Canonical OpenAPI response types checked for all 20 ToDo operation/status combinations; snapshot comparison passed. |
| PUT contract | Clarified | Existing PUT editable fields and recurrence due-date preservation documented; no feature expansion. |
| Enum transport | Retained | Existing enum transport behavior retained. |
| HTTP 204 metadata | Corrected in current contract | Removed false HTTP 204 content metadata; actual OpenAPI export and snapshot equality pass. |
| Timestamp offset validation | Outside scope | Strict offset transport behavior not changed; optional follow-up check. |
| Timestamp invariants | Corrected | Shared validation, timestamp assignment and completed sample timestamp changes. |
| Version overflow | Retained | Existing checked version increment retained; dedicated overflow regression not evidenced. |
| MCP test lifecycle | Partial | WaitAsync startup watchdog, primary initialization failure preserved; targeted startup/cleanup failure scenarios remain to verify. |
| Performance | Verified for measured environment | 26/26 performance tests, 2,880 measured concurrent requests, no HTTP/transport errors or responses at or above 500 ms. See distributions below. In-memory LoadTest results do not establish JSON/Docker latency. |
| MCP exposure and deployment security | Documented / verified in suite | MCP gating tests; no auth added. Default Docker port bindings are not loopback-only: trusted isolated network required. |
| Resource and style refinements | Outside scope | No unrelated resource/style/InfoController redesign; optional targeted follow-up. |
| Repository query and snapshot design | Retained | Shared comparer/query, defensive snapshots, short in-memory lock and optional list filters. |
| Application rules and dependency checks | Updated / verified in part | Application rules and documentation updated; historical evidence retained. Local transitive NuGet vulnerability query reported no known vulnerable packages. This was a local dependency check, not a CI result. |
| Recurring todo ownership | Retained / corrected | Existing repeat owner mapping preserved and made mandatory. |
| CI and agent workflow | T3-34 | Workflow, CI triggers, reviewer gate and agent changes addressed separately in T3-34. |

## Recorded verification (2026-12-05–2026-12-06)

| Check | Result |
|---|---|
| Baseline Release build and tests | 172/172 |
| Implementation checkpoint Release build and tests | 189/189, zero failures or skips; no build warnings reported; 7.9 s combined build/test command |
| REST media-type regression | 1/1; seven scenarios, including 409 and 415 |
| OpenAPI | All 20 ToDo operation/status media-type checks passed; UTF-8 snapshot regenerated; contract equality test passed in full suite |
| Hazardous construct search in `src` | One bounded `Task.Delay`; no reported Thread.Sleep, Task.Run or blocking task waits |
| Non-contention and cancellation | Invalid lock path and cancelled recovery preserve original data; Windows replacement failure preserves valid store and allows a subsequent successful update |
| Windows separate API processes | 7/7 PASS; distinct IDs, visibility, stale 409, synchronized race, consistent winner, 40 creations and valid shared JSON (41 records) |
| Docker build / health | Earlier application checkpoint: Linux image built; three containers, HTTP 200 on ports 5001–5003 |
| Docker data integrity | Distinct IDs; all 60 concurrent creations with exact ID/title/owner/version checks; total 65; stale update rejected with 409 |
| Docker restart | Exact sorted API payloads preserved across all three instances; physical JSON 65 records / 65 unique IDs |
| Cleanup | Isolated `t333-verify` containers, network and volume removed |
| NuGet vulnerability query | `dotnet list package --vulnerable --include-transitive`: no known vulnerable packages reported across four projects in the earlier local run |
| Git checkpoint | `072c4a2aed657b17d84d67e9278d5a7c294607d5`; 46 changed files; clean working tree immediately after commit |

Docker Engine 29.10.1 (Linux backend), Docker Desktop 4.101.0; local .NET runtime 10.0.12 reported by xUnit. The final local SDK version was 10.0.401. The local runs are not CI results. Docker was tested before the final REST/OpenAPI change; its restart check is a normal restart, not a power-loss simulation. The Windows replacement-failure test does not execute its failure-injection body on Linux.

## Performance evidence

The dedicated performance run on 2026-12-05 passed 26/26 tests. The concurrent measurements use `WebApplicationFactory<Program>` with `LoadTest`, which selects the in-memory repository. The direct controller profiling test also uses in-memory storage. These are local diagnostic results, not a production JSON persistence or network latency benchmark. Existing enforced 500 ms assertions remain unchanged; the concurrent load test reports the threshold and asserts request success.

Six endpoints at concurrency 10, 50 and 100, with three measured rounds per combination, produced 2,880 measured requests (warm-up/setup excluded). No HTTP or transport errors and no measured response at or above 500 ms were reported.

All durations below are milliseconds, taken from the recorded dedicated run.

| Endpoint | Concurrency | Average | P95 | P99 | Maximum |
|---|---:|---:|---:|---:|---:|
| `DELETE /api/todos/{id}` | 10 | 0.53 | 0.75 | 0.88 | 0.88 |
| `DELETE /api/todos/{id}` | 50 | 1.84 | 3.34 | 4.50 | 5.21 |
| `DELETE /api/todos/{id}` | 100 | 2.54 | 5.08 | 5.17 | 5.68 |
| `GET /api/todos` | 10 | 0.35 | 0.45 | 0.49 | 0.49 |
| `GET /api/todos` | 50 | 1.14 | 2.72 | 3.11 | 3.20 |
| `GET /api/todos` | 100 | 2.67 | 5.25 | 5.37 | 5.79 |
| `GET /api/todos/{id}` | 10 | 0.48 | 0.65 | 0.66 | 0.66 |
| `GET /api/todos/{id}` | 50 | 1.61 | 2.76 | 4.41 | 4.73 |
| `GET /api/todos/{id}` | 100 | 2.58 | 6.74 | 7.04 | 7.12 |
| `POST /api/todos` | 10 | 0.78 | 1.06 | 1.08 | 1.08 |
| `POST /api/todos` | 50 | 1.84 | 5.42 | 5.58 | 5.59 |
| `POST /api/todos` | 100 | 1.89 | 5.40 | 6.06 | 6.23 |
| `POST /api/todos/{id}/complete` | 10 | 1.56 | 3.03 | 3.10 | 3.10 |
| `POST /api/todos/{id}/complete` | 50 | 0.69 | 1.70 | 2.07 | 2.31 |
| `POST /api/todos/{id}/complete` | 100 | 2.37 | 4.76 | 5.21 | 6.55 |
| `PUT /api/todos/{id}` | 10 | 0.76 | 1.07 | 1.78 | 1.78 |
| `PUT /api/todos/{id}` | 50 | 2.20 | 6.89 | 9.26 | 10.16 |
| `PUT /api/todos/{id}` | 100 | 1.51 | 4.22 | 4.60 | 6.37 |

## Remaining verification limitations

- **Recovery failure injection:** separate backup-copy and recovery-specific replacement failure injections are not evidenced.
- **Cross-process testing:** the barrier synchronizes client submission, not a guaranteed internal repository interleaving. A separate-process batch-failure injection is not evidenced; existing repository tests verify duplicate-ID batch rejection without partial persistence. The new synchronized race was verified on Windows, not repeated in Docker.
- **MCP lifecycle:** targeted MCP startup/cleanup failure injection remains unverified; normal protocol and gating tests pass.
- **Version overflow:** a dedicated overflow regression has not been run. Strict timestamp offset validation and unrelated resource/style changes were outside the scope.
These are limitations of the verification performed, not evidence that the underlying defects persist. CI and independent review are separate from the local results.

## Final local verification — 2026-12-06

| Check | Result |
|---|---|
| .NET SDK | 10.0.401 |
| .NET runtime | 10.0.12 |
| Release build | PASS, exit code 0, 15.5 s |
| Release tests | 189/189 passed, exit code 0, 10.5 s |
| Failed / skipped tests reported by runner | 0 / 0 |
| TRX evidence | `T3-33-final.trx` (stored outside the repository) |
| Git diff check | No whitespace errors reported |
| Windows multi-process verification | 7/7 checks passed |

The recorded results are local verification. The limitations above remain applicable.
