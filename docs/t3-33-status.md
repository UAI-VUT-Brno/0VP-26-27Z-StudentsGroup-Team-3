# OVP-T3-33 — Application corrective hardening: verification checkpoint

Baseline: `8ee6edc419fe219c65a98e43284570b437e46a1a`. Baseline archive SHA-256: `bd3dd595184f6b48bb9b12abc2aefc319f31f76700716ec6f9f407905849eafb`. Local baseline was confirmed against `main` and 172 tests passed before edits. Current work is on `fix/t3-33-application-hardening`; the final candidate SHA and independent review are pending. All implementation and runtime evidence below refers to the manually applied batches, not the original partial archive.

## Decisions and constraints

D1: preserve cross-process semantics. The project owner explicitly approved one cancellation-aware `Task.Delay` call site in `AcquireCrossProcessLockAsync` after alternatives without timed waits were considered; the retry is limited to recognized sharing conflicts, at most 50 ms per interval, within a 10-second acquisition budget. No production `Thread.Sleep`, blanket I/O retry, blocking-task wait workaround or production `Task.Run` is approved. A process-local async gate and exclusive file handle protect the complete transaction. Synchronous file opening/metadata/atomic rename and in-memory parsing are intentional. The gate is process-wide even across different paths; no new lock registry is introduced.

D2–D5: mandatory `UserId` is the approved contract change; legacy invalid owners are rejected with original data preserved. No fabricated owners or real-data migration. Version checks bind the client request to the snapshot and are repeated atomically in the repository. Corrupt-file recovery copies the original before replacement. Existing functionality is preserved; no new due-date feature or unapproved media-type/status change. D6 belongs to T3-34.

## Resolution matrix

| IDs | Current disposition | Evidence / remaining work |
|---|---|---|
| G01 | Corrected | Async JSON operations and lazy initialization; no Sleep, one approved Delay; Windows and Docker tests passed. |
| G02 | Corrected in source | Recognized Windows/Linux sharing conflicts only; timeout retains cause; direct read distinguishes FileNotFoundException. Targeted non-contention failure cases still to verify. |
| G03 | Corrected in source, partially verified | Cancellable gate and I/O; pre-cancel and held-file-lock cancellation tests passed in suite. Additional before-commit cancellation verification pending. |
| G04 | Corrected in source, partially verified | Backup copy before replacement, syntax-only startup recovery, domain errors fail closed. Explicit backup/rename failure injection not yet evidenced. Atomic replacement is not power-loss durability. |
| G05 | Corrected | Snapshot/client version comparison, repository-side atomic check and interleaving regressions; stale HTTP 409 verified across processes/containers. |
| G06–G07 | Corrected | Shared validation, required owner, seed and mapping updates; invalid write/import cases and owner REST tests pass in suite. Legacy data must be migrated explicitly offline if needed. |
| G08 | Partially verified | Windows 5/5, Docker 60 writes, exact records and 65-item restart persistence. Separate-process same-version simultaneous winner and batch-failure scenarios still to verify. |
| G15 | Corrected / documented | First-access initialization; health is liveness only; no new readiness endpoint approved. |
| G16 | Open verification | Existing ProblemDetails media behavior retained; measure before considering a contract change. |
| G17 | Clarified | Existing PUT editable fields and recurrence due-date preservation documented; no feature expansion. |
| G18 | Retained | No unapproved strict enum transport change. |
| G19 | Corrected in current contract | Removed false HTTP 204 content metadata; actual OpenAPI export and snapshot equality pass. |
| G20 | P2 not targeted | Strict offset transport behavior not changed; optional follow-up check. |
| G21 | Corrected | Shared validation, timestamp assignment and completed sample timestamp changes. |
| G22 | P2 retained | Existing checked version increment retained; dedicated overflow regression not evidenced. |
| G23 | Partial | WaitAsync startup watchdog, primary initialization failure preserved; targeted startup/cleanup failure scenarios remain to verify. |
| G24 | Open evidence | Existing 500 ms assertions retained; full test suite passed. Detailed current diagnostic distributions and backend identification still to record. |
| G25 | Documented / verified in suite | MCP gating tests; no auth added. Default Docker port bindings are not loopback-only: trusted isolated network required. |
| G26–G27 | P2 not targeted | No unrelated resource/style/InfoController redesign; optional targeted follow-up. |
| G28 | Retained | Shared comparer/query, defensive snapshots, short in-memory lock and optional list filters. |
| G29/G31 (application) | Updated / partial | Current application rules, status and limitations; historical evidence kept. NuGet audit pending. |
| G32 (application) | Retained / corrected | Existing repeat owner mapping preserved and made mandatory. |
| G09–G14, G30, workflow G29/G31/G32 | T3-34 | Workflow, CI triggers, reviewer gate and agent changes excluded from this PR. |

## Recorded verification (2026-12-05)

| Check | Result |
|---|---|
| Baseline Release build and tests | 172/172, user-confirmed |
| Final application-code Release build | Successful, no warnings reported (user-confirmed) |
| xUnit including OpenAPI and MCP | 185/185, user-confirmed after fixing UTF-8 snapshot encoding |
| Hazardous construct search in `src` | One approved Task.Delay; zero Thread.Sleep, Task.Run, GetAwaiter().GetResult() matches in the reported search |
| Windows separate API processes | 5/5 PASS; distinct instance IDs, shared visibility, HTTP 409, 40 concurrent writes, valid JSON |
| Docker build / health | Linux image built; three containers, HTTP 200 on ports 5001–5003 |
| Docker data integrity | Distinct IDs; all 60 concurrent creations with exact ID/title/owner/version checks; total 65; stale update rejected with 409 |
| Docker restart | Exact sorted API payloads preserved across all three instances; physical JSON 65 records / 65 unique IDs |
| Cleanup | Isolated `t333-verify` containers, network and volume removed |

Docker Engine 29.10.1 (Linux backend), Docker Desktop 4.101.0; local .NET runtime 10.0.12 reported by xUnit. Record actual SDK version, final test TRX, build/test exit codes and NuGet gate result during final verification. The local run is not yet a CI result. The restart check is a normal restart, not a power-loss simulation.

## Before publication

- Record the final source diff and exact SHA; independently review it against the application issue and SOUL rules.
- Rebuild Release, rerun the complete suite with TRX, run the existing NuGet Audit gate, and record detailed performance measurements (including diagnostic exceedances).
- Verify remaining acceptance-criterion gaps noted above or obtain explicit approval for deferral. No approval to defer confirmed P0/P1 defects is inferred.
- Keep workflow and CI changes for T3-34. Do not claim a final release or complete closure of every finding until these checks and decisions are recorded.
