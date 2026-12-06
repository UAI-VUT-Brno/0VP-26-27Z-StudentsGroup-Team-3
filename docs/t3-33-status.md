# OVP-T3-33 — Application corrective hardening: verification and audit disposition

Baseline: `8ee6edc419fe219c65a98e43284570b437e46a1a`. Baseline archive SHA-256: `bd3dd595184f6b48bb9b12abc2aefc319f31f76700716ec6f9f407905849eafb`. Local baseline was confirmed against `main` and 172 tests passed before edits. Current work is on `fix/t3-33-application-hardening`; the first implementation checkpoint is `072c4a2aed657b17d84d67e9278d5a7c294607d5` (189 tests passed before commit). The subsequent Windows same-version race was added and verified in the working tree. The final candidate SHA and independent pre-publication review are pending. All implementation and runtime evidence below refers to the manually applied batches, not the original partial archive.

## Decisions and constraints

D1: preserve cross-process semantics. The project owner explicitly approved one cancellation-aware `Task.Delay` call site in `AcquireCrossProcessLockAsync` after alternatives without timed waits were considered; the retry is limited to recognized sharing conflicts, at most 50 ms per interval, within a 10-second acquisition budget. No production `Thread.Sleep`, blanket I/O retry, blocking-task wait workaround or production `Task.Run` is approved. A process-local async gate and exclusive file handle protect the complete transaction. Synchronous file opening/metadata/atomic rename and in-memory parsing are intentional. The gate is process-wide even across different paths; no new lock registry is introduced.

D2–D5: mandatory `UserId` is the approved contract change; legacy invalid owners are rejected with original data preserved. No fabricated owners or real-data migration. Version checks bind the client request to the snapshot and are repeated atomically in the repository. Corrupt-file recovery copies the original before replacement. Existing functionality is preserved; no new due-date feature or unapproved status change. The project owner separately approved G16/A07 on 2026-12-06: use `application/problem+json` for default REST error responses and document canonical media types. D6 belongs to T3-34.

## Resolution matrix

| IDs | Current disposition | Evidence / remaining work |
|---|---|---|
| G01 | Corrected | Async JSON operations and lazy initialization; no Sleep, one approved Delay; Windows and Docker tests passed. |
| G02 | Corrected / targeted verification | Recognized sharing conflicts only; timeout retains cause; direct read distinguishes FileNotFoundException. Invalid lock path propagates an I/O or access failure without changing the store. |
| G03 | Corrected / targeted verification | Cancellable gate and I/O; pre-cancel, held-file-lock cancellation and cancellation during recovery verified. Not every possible cancellation boundary was separately injected. |
| G04 | Corrected in source, partially verified | Backup precedes replacement; syntax-only startup recovery; domain errors fail closed. Cancellation during recovery preserves original and backup; Windows failed atomic replacement preserves the previous valid store and caller version. Separate backup-copy failure and recovery-specific replacement failure injections are not evidenced. Atomic replacement is not power-loss durability. |
| G05 | Corrected | Snapshot/client version comparison, repository-side atomic check and interleaving regressions; stale HTTP 409 verified across processes/containers. |
| G06–G07 | Corrected | Shared validation, required owner, seed and mapping updates; invalid write/import cases and owner REST tests pass in suite. Legacy data must be migrated explicitly offline if needed. |
| G08 | Partially verified | Windows 7/7, including synchronized same-version updates (one 200, one 409), exact winning state, 40 creations and 41 records. Docker 60 writes, exact records and 65-item restart persistence. Repository duplicate-ID batch rejection tested; separate-process batch-failure injection not evidenced. |
| G15 | Corrected / documented | First-access initialization; health is liveness only; no new readiness endpoint approved. |
| G16 | Corrected / verified | Explicitly approved removal of controller-wide JSON response override; regression verifies default REST success and error media types (200, 400, 404, 409, 415). Canonical OpenAPI response types checked for all 20 ToDo operation/status combinations; snapshot comparison passed. |
| G17 | Clarified | Existing PUT editable fields and recurrence due-date preservation documented; no feature expansion. |
| G18 | Retained | No unapproved strict enum transport change. |
| G19 | Corrected in current contract | Removed false HTTP 204 content metadata; actual OpenAPI export and snapshot equality pass. |
| G20 | P2 not targeted | Strict offset transport behavior not changed; optional follow-up check. |
| G21 | Corrected | Shared validation, timestamp assignment and completed sample timestamp changes. |
| G22 | P2 retained | Existing checked version increment retained; dedicated overflow regression not evidenced. |
| G23 | Partial | WaitAsync startup watchdog, primary initialization failure preserved; targeted startup/cleanup failure scenarios remain to verify. |
| G24 | Verified for measured environment | 26/26 performance tests, 2,880 measured concurrent requests, no HTTP/transport errors or responses at or above 500 ms. See distributions below. In-memory LoadTest results do not establish JSON/Docker latency. |
| G25 | Documented / verified in suite | MCP gating tests; no auth added. Default Docker port bindings are not loopback-only: trusted isolated network required. |
| G26–G27 | P2 not targeted | No unrelated resource/style/InfoController redesign; optional targeted follow-up. |
| G28 | Retained | Shared comparer/query, defensive snapshots, short in-memory lock and optional list filters. |
| G29/G31 (application) | Updated / verified in part | Application rules and documentation updated; historical evidence retained. Local transitive NuGet vulnerability query reported no known vulnerable packages; final-candidate gate and independent review remain pending. |
| G32 (application) | Retained / corrected | Existing repeat owner mapping preserved and made mandatory. |
| G09–G14, G30, workflow G29/G31/G32 | T3-34 | Workflow, CI triggers, reviewer gate and agent changes excluded from this PR. |

## Recorded verification (2026-12-05–2026-12-06)

| Check | Result |
|---|---|
| Baseline Release build and tests | 172/172, operator-confirmed |
| Implementation checkpoint Release build and tests | 189/189, zero failures or skips; no build warnings reported; 7.9 s combined build/test command |
| REST media-type regression | 1/1; seven scenarios, including 409 and 415 |
| OpenAPI | All 20 ToDo operation/status media-type checks passed; UTF-8 snapshot regenerated; contract equality test passed in full suite |
| Hazardous construct search in `src` | One approved Task.Delay; no reported Thread.Sleep, Task.Run or blocking task waits |
| Non-contention and cancellation | Invalid lock path and cancelled recovery preserve original data; Windows replacement failure preserves valid store and allows a subsequent successful update |
| Windows separate API processes | 7/7 PASS, operator-confirmed after first commit; distinct IDs, visibility, stale 409, synchronized race, consistent winner, 40 creations and valid shared JSON (41 records) |
| Docker build / health | Earlier application checkpoint: Linux image built; three containers, HTTP 200 on ports 5001–5003 |
| Docker data integrity | Distinct IDs; all 60 concurrent creations with exact ID/title/owner/version checks; total 65; stale update rejected with 409 |
| Docker restart | Exact sorted API payloads preserved across all three instances; physical JSON 65 records / 65 unique IDs |
| Cleanup | Isolated `t333-verify` containers, network and volume removed |
| NuGet vulnerability query | `dotnet list package --vulnerable --include-transitive`: no known vulnerable packages reported across four projects in the earlier local run |
| Git checkpoint | `072c4a2aed657b17d84d67e9278d5a7c294607d5`; 46 changed files; clean working tree immediately after commit |

Docker Engine 29.10.1 (Linux backend), Docker Desktop 4.101.0; local .NET runtime 10.0.12 reported by xUnit. The exact SDK version is not yet recorded. The local runs are not CI results. Docker was tested before the final REST/OpenAPI change; its restart check is a normal restart, not a power-loss simulation. The Windows replacement-failure test does not execute its failure-injection body on Linux.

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

## Remaining limitations and publication gate

- G04: separate backup-copy and recovery-specific replacement failure injections are not evidenced.
- G08: the barrier synchronizes client submission, not a guaranteed internal repository interleaving. A separate-process batch-failure injection is not evidenced; existing repository tests verify duplicate-ID batch rejection without partial persistence. The new synchronized race was verified on Windows, not repeated in Docker.
- G23: targeted MCP startup/cleanup failure injection remains unverified; normal protocol and gating tests pass.
- G22: a dedicated overflow regression remains a P2 follow-up. G20/G26/G27 remain optional or out of scope as recorded above.
- These are verification limitations, not evidence that the underlying defects persist. Any unmet mandatory acceptance criterion or confirmed P0/P1 deferral must be explicitly resolved or approved before publication; no blanket approval is inferred.
- Final candidate: record the SDK version, Release build and test exit codes, actual test count and TRX evidence; repeat the existing NuGet audit gate. The final SHA belongs in the PR evidence after the final commit, not as a self-referential hash inside this file.
- Independently review the exact final candidate against the application issue and SOUL rules before publication. Keep CI, reviewer-gate and agent changes in T3-34. Do not claim CI success or complete acceptance before these gates pass.

## Final local verification — 2026-12-06

- .NET SDK: 10.0.401.
- .NET runtime: 10.0.12.
- Release build: PASS, exit code 0, 15.5 s.
- Release tests: 189/189 passed, exit code 0, 10.5 s.
- Failed tests: 0.
- Skipped tests reported by the runner: 0.
- TRX evidence: T3-33-final.trx, stored outside the repository.
- Git diff check: no whitespace errors reported.
- Windows multi-process verification: 7/7 checks passed.

These results represent local verification, not a GitHub Actions CI result.
Previously documented coverage limitations remain applicable.
