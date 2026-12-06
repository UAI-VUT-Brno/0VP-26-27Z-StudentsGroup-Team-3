# Code Audit

This document records the comprehensive code audit of OVP-T3-32: the reviewed scope, all findings with their classification, the corrections that were implemented and the reasons for retaining the remaining implementation decisions.

## 1. Baseline and Method

| Item | Value |
|---|---|
| Baseline | Branch `refactor/t3-31-dotnet-abstractions` at `66916d7` (OVP-T3-31, PR #85), based on `main` at `2031e28` |
| Baseline verification | Release build without warnings, 163 / 163 tests passed |
| Final verification | After synchronization with `main` at `54c5b98` (OVP-T3-31 merged); see section 7 |
| Reviewed | All 21 production source files in `UAI.ZeroVP.DTO`, `UAI.ZeroVP.Data` and `UAI.ZeroVP.API`, `Program.cs` configuration, `appsettings.json`, the test project and the related documentation |

The audit followed the methodology of the issue:

1. Establish the baseline (table above).
2. Read-only review of all source files against the audit scope (language constructs, nullability and invariants, semantics, architecture, concurrency, contracts, reliability and security, test quality).
3. Record findings with file and line references. Line numbers refer to the baseline commit.
4. Classify each finding by severity and category, and distinguish confirmed defects from improvements and design trade-offs.
5. Implement corrections in separate, reviewable commits with regression tests.
6. Justify every finding that is not corrected.

Standard .NET abstractions were reviewed in OVP-T3-31 (`docs/dotnet-abstractions.md`). Its deferred items D1 and D2 are resolved or justified here (A05, A11). Its mandatory item D3 (blocking constructs in the JSON repository) is recorded as A09 and deferred to the follow-up issue.

Severity levels follow the issue: **Critical**, **High**, **Medium**, **Low** and **Informational**.

## 2. Summary

No critical or high-severity findings were identified. The layering, dependency injection, optimistic concurrency, atomic batch inserts, cancellation handling and the MCP read-only boundary are implemented correctly.

| ID | Severity | Category | Finding | Resolution |
|---|---|---|---|---|
| A01 | Medium | Semantic correctness | Completing an already completed todo increments its version | **Fixed** |
| A02 | Medium | Data integrity | JSON storage accepts entities that violate domain invariants | **Fixed** |
| A03 | Low | Configuration | An empty storage path fails late with an unclear error | **Fixed** |
| A04 | Low | Duplicated logic | Recurring todo mapping and text normalization are duplicated | **Fixed** |
| A05 | Low | Duplicated logic | Sample data is duplicated in both repositories | **Fixed** |
| A06 | Low | Security / logging | Todo titles are written to log files | **Fixed** |
| A07 | Medium | Contracts | Error responses are served as `application/json` instead of `application/problem+json` | Justified; follow-up issue proposed |
| A08 | Medium | Contracts | Regular todos cannot get a due date, and the "full update" documentation does not cover `dueAtUtc` | Justified; follow-up issue proposed |
| A09 | Medium | Concurrency | Blocking waits (`Thread.Sleep`) and synchronous I/O inside asynchronous repository methods | **Mandatory fix, deferred** to the follow-up issue (OVP-T3-31, D3) |
| A10 | Low | Reliability | Any `IOException` while acquiring the file lock is retried for 10 seconds | Justified |
| A11 | Informational | Concurrency | The static `FileLock` is shared by all JSON repository instances | Justified |
| A12 | Informational | Implementation quality | `ExecuteWrite` restores the in-memory snapshot although the next operation reloads the file | Justified |
| A13 | Informational | Contracts | REST ignores an empty `userId` filter, MCP rejects it | Justified |
| A14 | Low | Implementation quality | `/api/info` computes uptime from two different clocks | Justified |
| A15 | Low | Validation | Text length limits are checked before trimming | Justified |
| A16 | Informational | Nullability | Null-forgiving operator on `FirstDueAtUtc` | Justified |
| A17 | Informational | Implementation quality | `ApplyTo` sets `UpdatedAtUtc` twice | Justified |
| A18 | Low | Test quality | A unit test asserts a fixed time limit | Justified |

## 3. Corrected Findings

### A01 – Completing an already completed todo increments its version (Medium)

- **Location:** `src/UAI.ZeroVP.API/Controllers/TodosController.cs:324–355` (`Complete`).
- **Evidence:** `Complete` always calls `SetCompletionState(true, now)` and `UpdateAsync`. For a todo that is already completed, `SetCompletionState` correctly keeps `CompletedAtUtc`, but `UpdateAsync` still increments `Version` and the mapper changes `UpdatedAtUtc`.
- **Root cause:** the operation did not distinguish a real state transition from a repeated request.
- **Impact:** a repeated or retried `POST /api/todos/{id}/complete` changes nothing visible but invalidates the version that other clients hold. Their next `PUT` fails with a spurious `409 Conflict`. A retried request after a network timeout produces the same effect.
- **Correction:** if the todo is already completed, `Complete` returns `200 OK` with the unchanged todo without updating it. The response status and body shape are unchanged, and `docs/openapi.json` is not affected. The behavior is documented in `docs/OpenAPI.md` (section "Optimistic Concurrency Control").
- **Contract note:** this changes observable behavior (the version no longer increments on a repeated completion). It is listed here explicitly for approval in the review, as required by the constraints of the issue.
- **Regression tests:** `TodosControllerTests.Complete_AlreadyCompletedTodo_ReturnsTodoWithoutChangingVersion`, `Complete_OpenTodo_IncrementsVersion`, `TodoMapperTests.SetCompletionState_CompletingCompletedTodo_KeepsCompletedAtUtc`.

### A02 – JSON storage accepts entities that violate domain invariants (Medium)

- **Location:** `src/UAI.ZeroVP.Data/Json/JsonFileTodoRepository.cs:162` (`ReloadFromFile`).
- **Evidence:** `System.Text.Json` does not enforce nullable reference type annotations by default. A stored item with `"Title": null` was therefore loaded into the non-nullable `Title` property. An empty title and `"Version": 0` were accepted as well.
- **Root cause:** the storage loader validated the JSON syntax, `null` items and duplicate IDs, but not the invariants that every other layer relies on.
- **Impact:** an item with `Version` 0 can never be updated, because `PUT` requires `version >= 1` and returns `400`. A `null` title violates the non-nullable contract of `TodoItemDto.Title` and can cause `NullReferenceException` in code that relies on the annotation. Such files can result from manual edits, external tools or a broken shared volume.
- **Correction:** the serializer options enable `RespectNullableAnnotations`, and the loader rejects items without a title or with a version below 1 with `JsonException`. These items are handled exactly like invalid JSON: at startup the file is moved to a backup and storage starts clean; during operation the error is raised and the file is never silently overwritten.
- **Regression tests:** `JsonFileTodoRepositoryTests.StoredItemViolatingInvariants_IsTreatedAsCorruptedStorage` (null title, whitespace title, version 0). The existing test `LegacyFileWithoutUserId_LoadsWithNullUserId` confirms that legitimately optional properties are still accepted.

### A03 – An empty storage path fails late with an unclear error (Low)

- **Location:** `src/UAI.ZeroVP.Data/Json/JsonFileTodoRepository.cs:50`.
- **Evidence:** an empty or whitespace `TodoStorage:FilePath` was accepted by the constructor and failed only in `Path.GetFullPath` while acquiring the first lock, with a generic message that does not name the setting.
- **Correction:** the constructor rejects an empty path with an `ArgumentException` that names `TodoStorage:FilePath`. With the default registration this happens when the repository is first resolved.
- **Regression test:** `JsonFileTodoRepositoryTests.Constructor_EmptyFilePath_ThrowsArgumentException`.

### A04 – Duplicated recurring todo mapping and text normalization (Low)

- **Location:** `src/UAI.ZeroVP.API/Controllers/TodosController.cs:187–201`, `src/UAI.ZeroVP.API/Mapping/TodoMapper.cs:34` and `:51`.
- **Evidence:** `Repeat` built `TodoItem` instances directly and repeated the title trimming, description normalization and user normalization of `TodoMapper`. The description normalization existed in three places.
- **Impact:** a future change of the normalization rules could be applied to single todos but missed for recurring todos.
- **Correction:** `TodoMapper.ToOccurrence(request, nowUtc, dueAtUtc)` creates one occurrence, and the private `NormalizeOptionalText` is the single normalization rule for optional text, also used by `NormalizeUserId`. `SOUL.md` (section 3) no longer describes `Repeat()` as an exception.
- **Regression test:** `TodoMapperTests.ToOccurrence_NormalizesTextAndSetsDueDate`; the existing recurring todo tests cover the endpoint.

### A05 – Sample data duplicated in both repositories (Low)

- **Location:** `src/UAI.ZeroVP.Data/InMemory/InMemoryTodoRepository.cs:218`, `src/UAI.ZeroVP.Data/Json/JsonFileTodoRepository.cs:464` (OVP-T3-31, D1).
- **Correction:** the internal `TodoSampleData.Create(nowUtc)` defines the sample items once; both repositories use it.
- **Regression test:** `JsonFileTodoRepositoryTests.SeedSampleData_CreatesSameItemsAsInMemoryRepository`.

### A06 – Todo titles written to log files (Low)

- **Location:** `src/UAI.ZeroVP.API/Controllers/TodosController.cs:137`.
- **Evidence:** creating a todo logged its title at `Information` level. Serilog writes these messages to rolling log files in the user profile.
- **Impact:** titles are free user content and can contain personal data. Logs should identify the record, not copy its content.
- **Correction:** the message logs only the todo identifier, consistent with the deletion message.

## 4. Findings Not Corrected

### A07 – Error responses served as `application/json` (Medium)

- **Location:** `src/UAI.ZeroVP.API/Controllers/TodosController.cs:17` (class-level `[Produces("application/json")]`), likewise `InfoController`.
- **Evidence:** the attribute sets the content type of every result, including `ProblemDetails` and `ValidationProblemDetails`, which RFC 9457 defines as `application/problem+json`. The issue was observed independently in benchmark run B1 and demo run D2 (`docs/issue-to-pr.md`).
- **Reason for not correcting:** fixing it changes the documented media types of all endpoints, `docs/openapi.json` and the expectations of existing clients and tests. The constraints of the issue require explicit approval for public contract changes. A follow-up issue is proposed.

### A08 – No due date for regular todos (Medium)

- **Location:** `src/UAI.ZeroVP.DTO/CreateTodoItemRequest.cs`, `src/UAI.ZeroVP.DTO/UpdateTodoItemRequest.cs:7`, `src/UAI.ZeroVP.API/Controllers/TodosController.cs:230`.
- **Evidence:** `TodoItemDto` exposes `dueAtUtc`, but only recurring todos can set it. `PUT` is documented as a full update in which omitted properties are overwritten with default values, yet `dueAtUtc` is not part of the request and is preserved.
- **Reason for not correcting:** adding `dueAtUtc` to the create and update requests is a contract change that needs approval. Correcting only the wording changes the XML documentation and therefore `docs/openapi.json`; both belong in the same follow-up issue so the contract is changed once.

### A09 – Blocking waits inside asynchronous methods (Medium, mandatory fix deferred)

- **Location:** `src/UAI.ZeroVP.Data/Json/JsonFileTodoRepository.cs:82–84` (`AcquireCrossProcessLock`) and the synchronous file I/O in `ReloadFromFile` and `PersistToFile`.
- **Evidence:** the JSON repository waits for the cross-process lock with `Thread.Sleep(50)` for up to 10 seconds, performs file I/O synchronously and returns completed tasks. Under contention between instances, this blocks thread-pool threads.
- **Classification:** blocking constructs such as `Thread.Sleep` inside asynchronous code are not accepted in this project. This is therefore a required correction, not a retained design decision, as classified in OVP-T3-31 (`docs/dotnet-abstractions.md`, D3).
- **Deferral:** the correction requires an asynchronous refactoring of the storage layer (an awaitable in-process lock such as `SemaphoreSlim`, `Task.Delay` while waiting for the cross-process lock, asynchronous file I/O, and initialization on the first operation instead of in the constructor). It is explicitly deferred to the follow-up issue that consolidates the remaining findings of this audit with the results of the independent audits (section 8), so that this pull request keeps its reviewed scope.

### A10 – Broad retry on `IOException` (Low)

`AcquireCrossProcessLock` retries on every `IOException` (`JsonFileTodoRepository.cs:82`), so an I/O error other than a sharing violation is reported after 10 seconds as a `TimeoutException`. Distinguishing sharing violations requires platform-specific error codes. Permission errors (`UnauthorizedAccessException`) are not retried, the directory is created before the loop, and the timeout message names the storage file, so the remaining cases are rare and still diagnosable.

### A11 – Static `FileLock` (Informational)

`FileLock` (`JsonFileTodoRepository.cs:27`) is static, so all JSON repository instances in a process share it, including instances with different files (OVP-T3-31, D2). This is correct: it only serializes unrelated files within the same process, which happens only in tests. A per-path lock registry would add complexity without a practical benefit.

### A12 – Redundant snapshot restore (Informational)

`ExecuteWrite` restores the previous in-memory state when a mutation or persistence fails (`JsonFileTodoRepository.cs:210`), although every operation reloads the file before using the state. The restore is cheap at the current data size and keeps the in-memory state consistent even if a future method used it without reloading. It is retained as a defensive measure.

### A13 – Different handling of an empty `userId` filter (Informational)

REST ignores an empty or whitespace `userId` query value, while the MCP tool rejects it with `INVALID_ARGUMENT` (`TodoTools.cs:38`). Both behaviors are intentional and documented (`docs/OpenAPI.md`, `docs/mcp.md`): REST follows the lenient query-string convention of the existing endpoints, MCP gives AI clients an explicit error.

### A14 – Uptime computed from two clocks (Low)

`/api/info` subtracts the real process start time from `TimeProvider.GetUtcNow()` (`InfoController.cs:62`). In production both use the system clock and the value is correct. Only a test with a fake time provider would see a meaningless uptime, and no test asserts it.

### A15 – Length limits checked before trimming (Low)

`[StringLength]` validates the raw input (for example `CreateTodoItemRequest.cs:15`), while the mapper stores the trimmed value. A title of at most 200 characters with surrounding whitespace that exceeds the limit is rejected, although the stored value would fit. Rejecting such input is safe, and changing it would require custom validation for a rare case.

### A16 – Null-forgiving operator on `FirstDueAtUtc` (Informational)

`Repeat` uses `request.FirstDueAtUtc!.Value` (`TodosController.cs:180`). `FirstDueAtUtc` is nullable only to detect a missing value, `[Required]` makes it mandatory, and `[ApiController]` rejects invalid requests before the action runs. The operator documents this established invariant.

### A17 – `UpdatedAtUtc` set twice (Informational)

`ApplyTo` sets `UpdatedAtUtc` (`TodoMapper.cs:55`) after `SetCompletionState` has already set it to the same value (`:71`). The redundancy has no effect and keeps `ApplyTo` explicit about every field it changes.

### A18 – Fixed time limit in a unit test (Low)

`PerformanceProfilingTests` asserts that a sequence of controller calls takes less than 500 ms (`PerformanceProfilingTests.cs:59`). On a very slow or overloaded CI runner this could fail without a defect. The limit is generous for in-memory calls and the test has not failed in CI, so it is retained; the HTTP load tests deliberately avoid latency assertions for the same reason.

## 5. Nullability and Domain Invariants

| Property | Mandatory | Enforced by |
|---|---|---|
| `Id` | Yes | `required Guid`, generated by the mapper |
| `Title` | Yes, non-empty, at most 200 characters | DTO validation (`[Required]`, `[StringLength]`), mapper trimming, `required string`, storage loader (A02) |
| `Description` | No | Optional by contract; empty text is normalized to `null` |
| `UserId` | No | Optional by contract (OVP-T3-10): unassigned todos and storage files created before the field existed are valid; empty text is normalized to `null` |
| `Priority` | Yes | Non-nullable enum with default `Normal`, `[EnumDataType]` |
| `IsCompleted` / `CompletedAtUtc` | Yes / only when completed | Kept consistent by `SetCompletionState`, the only place that changes them |
| `CreatedAtUtc`, `UpdatedAtUtc` | Yes | Set by the mapper from `TimeProvider` |
| `DueAtUtc` | No | Optional; set only for recurring todos (A08) |
| `Version` | Yes, at least 1 | Initialized to 1, incremented only inside the repository, validated in `PUT` and by the storage loader (A02) |

Optional request parameters and filters (`isCompleted`, `userId`, `priority` in MCP, `description`) are legitimately nullable and were not changed.

## 6. Reviewed Areas Without Findings

- **Architecture:** project references follow `SOUL.md` (DTO ← Data ← API); controllers and MCP tools depend only on `ITodoRepository`; mapping is in `TodoMapper` (A04 removed the last exception).
- **Dependency injection:** repositories, options and `TimeProvider` are singletons, controllers are created per request, and no singleton depends on a scoped service.
- **Optimistic concurrency and atomicity:** the version comparison and increment happen inside the repository lock; batch inserts validate all IDs before inserting and roll back on failure; the JSON repository holds both locks during the whole read-modify-write cycle.
- **Cancellation:** every controller action and MCP tool passes its `CancellationToken` to the repository, and the repositories check it before and inside locked sections.
- **REST, MCP and OpenAPI consistency:** endpoint status codes match their `[ProducesResponseType]` declarations, and `OpenApiContractTests` verifies that `docs/openapi.json` matches the generated specification.
- **Security:** MCP is limited to `Development` with explicit configuration and is read-only; the API exposes no secrets; storage paths come only from configuration.

## 7. Verification

| Check | Result |
|---|---|
| Release build | Passed, 0 warnings |
| Automated tests | 172 / 172 passed after synchronization with `main` (162 on `main` plus 10 new test cases) |
| `docs/openapi.json` | Unchanged; `OpenApiContractTests` passed |
| `git diff --check` | Passed |

New test cases: 2 in `TodosControllerTests`, 2 in `TodoMapperTests` and 6 in `JsonFileTodoRepositoryTests`.

## 8. Proposed Follow-up Issues

The remaining findings are consolidated with the results of independent audits in a separate follow-up issue. From this audit, it should include:

1. **Use `application/problem+json` for error responses (A07).** Remove the class-level `[Produces("application/json")]` or restrict it to success responses, regenerate `docs/openapi.json` and update the tests that assert the media type.
2. **Due dates for regular todos (A08).** Add an optional `dueAtUtc` to the create and update requests with UTC validation, define its full-update semantics, and regenerate `docs/openapi.json`.
3. **Asynchronous JSON storage (A09, mandatory).** Replace `Thread.Sleep` and the synchronous file I/O with an awaitable in-process lock, `Task.Delay` and asynchronous file operations, and move the storage initialization from the constructor to the first operation.

## T3-33 follow-up status

The preceding sections record the historical T3-32 audit, including its original optional-owner contract and test counts.

A09/D3 is corrected in T3-33 through asynchronous file I/O, first-access initialization, a cancellable process-local gate and the single approved bounded asynchronous delay for recognized cross-process lock contention.

A02/G06/G07 extend validation and require explicit ownership. A08/G17 clarifies the existing PUT contract without adding a regular-todo due-date feature.

A07/G16 is corrected with explicit approval: REST ProblemDetails responses use `application/problem+json` by default, successful JSON responses retain `application/json`, and the OpenAPI specification documents the canonical response media types. Runtime behavior, a regression test and specification consistency have been verified.

See [T3-33 status](t3-33-status.md) for the current resolution matrix, verification evidence and remaining coverage limitations.
