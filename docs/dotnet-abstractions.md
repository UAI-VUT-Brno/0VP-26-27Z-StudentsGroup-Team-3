# Use of Standard .NET Abstractions

This document records the audit of OVP-T3-31: where the codebase uses custom implementations of functionality that .NET already provides, which standard interfaces and abstractions were adopted, and why the remaining custom abstractions are kept.

## 1. Scope and Method

All production projects were reviewed: `UAI.ZeroVP.DTO`, `UAI.ZeroVP.Data` and `UAI.ZeroVP.API` (19 source files). The review followed the constraints of the issue and `SOUL.md`:

- prefer a standard .NET interface only where it provides equivalent or better functionality,
- keep justified domain-specific abstractions such as `ITodoRepository`,
- preserve the REST, MCP and OpenAPI contracts, sorting semantics, thread safety, atomicity and optimistic concurrency,
- avoid refactoring for its own sake and new dependencies.

Findings outside the scope of standard abstractions (for example duplicated sample data or the static file lock) are listed as deferred to OVP-T3-32, the comprehensive code audit.

## 2. Summary

| # | Area | Finding | Decision |
|---|---|---|---|
| A1 | Comparison | The list order (priority descending, then creation time ascending) was implemented twice, once in each repository | **Adopted** `IComparer<TodoItem>` (`TodoItemListOrderComparer`) |
| A2 | Duplicated logic | The list filters of `GetAllAsync` were implemented twice | **Centralized** in one internal query extension used by both repositories |
| A3 | Synchronization | Both repositories locked on a plain `object` | **Adopted** `System.Threading.Lock` |
| A4 | Collections | Both repositories used `ConcurrentDictionary`, although every access already runs inside a lock | **Replaced** with `Dictionary<TKey,TValue>` |
| A5 | Synchronization | `PersistToFile` acquired the process-wide lock again while its callers already held it | **Removed** the nested lock; the method documents that callers hold both locks |
| R1 | Domain abstraction | `ITodoRepository` | **Retained** |
| R2 | Comparison | `IComparable<T>`, `IEquatable<T>`, `IEqualityComparer<T>` for `TodoItem` | **Not adopted** |
| R3 | Copying | `TodoItem.Clone()` instead of `ICloneable` | **Retained** |
| R4 | Collections | `IReadOnlyList<T>` in repository and API signatures | **Retained** (already standard) |
| R5 | Resources | `IDisposable` / `IAsyncDisposable` | **Already applied where needed**; repositories do not need it |
| R6 | Configuration | Options classes registered directly instead of `IOptions<T>` | **Retained** |
| R8 | Errors | Custom `TodoConcurrencyException` | **Retained** |
| D1 | Duplicated logic | Identical sample-data seeding in both repositories | **Deferred** to OVP-T3-32 |
| D2 | Synchronization | The static `FileLock` is shared by all JSON repository instances, including instances with different file paths | **Deferred** to OVP-T3-32 |
| D3 | Synchronization | Blocking `Thread.Sleep` polling and synchronous file I/O in the JSON repository | **Corrected in T3-33**; approved bounded asynchronous retry and local/Windows/Docker verification |

## 3. Adopted Changes

### A1 – `IComparer<TodoItem>` for the list order

Both repositories sorted the result of `GetAllAsync` with the same inline expression:

```csharp
.OrderByDescending(item => item.Priority)
.ThenBy(item => item.CreatedAtUtc)
```

The rule is part of the repository contract (the REST and MCP documentation describe the list as sorted by priority and creation date), but it existed in two places that could drift apart. Only the in-memory repository had a test for it (`InMemoryTodoRepositoryTests.GetAllAsync_SortsByPriorityThenCreatedAt`); the order of the JSON repository was not tested.

`TodoItemListOrderComparer` (`src/UAI.ZeroVP.Data/Entities/TodoItemListOrderComparer.cs`) implements the standard `IComparer<TodoItem>` interface and is used with `Enumerable.Order(IComparer<T>)`:

- Higher priority is listed first. `TodoPriority` defines `Low = 0`, `Normal = 1` and `High = 2`, so comparing the enum values matches the domain meaning.
- Within the same priority, older items are listed first.
- Items with the same priority and creation time compare as equal. `Order` is a stable sort, exactly like the former `OrderByDescending` / `ThenBy` chain, so their relative order is unchanged.
- `null` is listed first, following the `IComparer<T>` convention. Repositories never contain `null` items.

The comparer is stateless and exposed as a singleton (`TodoItemListOrderComparer.Instance`).

### A2 – Shared list query

The filters `isCompleted` and `userId` were also duplicated. The internal extension method `ApplyListQuery` (`src/UAI.ZeroVP.Data/Entities/TodoItemQueryExtensions.cs`) applies both filters and the list order. Both repositories call it, so filtering and ordering are defined once. The method is internal because it is an implementation detail of the Data layer, not part of its public contract.

### A3 – `System.Threading.Lock`

Since .NET 9, `System.Threading.Lock` is the dedicated type for mutual exclusion. The C# `lock` statement recognizes it and uses its scope-based API instead of `Monitor` on an arbitrary object. It states the purpose of the field explicitly, cannot be confused with an object used for other purposes, and is the recommended choice for new code on .NET 9 and later. Both `InMemoryTodoRepository._writeLock` and `JsonFileTodoRepository.FileLock` now use it. The scope of each lock is unchanged.

### A4 – `Dictionary` instead of `ConcurrentDictionary`

Both repositories stored their items in a `ConcurrentDictionary`, but every read and write already runs inside the repository lock. The lock is required anyway, because batch inserts, version-checked updates and the JSON reload must be atomic as a whole, which a concurrent collection cannot guarantee by itself. The concurrent collection therefore added overhead and suggested thread safety that the code did not rely on. A plain `Dictionary<Guid, TodoItem>` is sufficient. The class documentation now describes the actual synchronization.

The only writes outside the lock are the sample-data seeding in the constructors, which run before the instance is shared.

### A5 – No nested lock in `PersistToFile`

`PersistToFile` locked `FileLock` again, although both callers (`InitializeStorage` and `ExecuteWrite`) already hold it together with the cross-process lock. The nested lock was redundant and relied on lock reentrancy. It was removed. Like `ReloadFromFile`, the method now documents that callers must hold both storage locks.

## 4. Retained Abstractions and Decisions

### R1 – `ITodoRepository`

A domain-specific repository interface is the intended abstraction boundary between the API and storage (`SOUL.md`, section 3). No framework interface provides the same operations with optimistic concurrency and atomic batch inserts. It is retained.

### R2 – No `IComparable<T>`, `IEquatable<T>` or `IEqualityComparer<T>` for `TodoItem`

- **`IComparable<T>`** would declare a single natural order of the entity. The list order is a query rule of the repositories, not an intrinsic property of a todo, and other orders (for example by due date) are equally valid. An explicit `IComparer<T>` expresses this better.
- **`IEquatable<T>` / `IEqualityComparer<T>`:** the identity of a todo is its `Id`. Repositories key their dictionaries by `Guid`, so no equality on the entity is needed. Value equality on a mutable entity would also be wrong for hash-based collections, because its hash code would change when a property changes.

### R3 – `TodoItem.Clone()` instead of `ICloneable`

`ICloneable` returns `object` and does not specify whether the copy is deep or shallow, so .NET design guidelines advise against it in public APIs. The strongly typed `Clone()` method is clearer. Converting the entity to a `record` to use `with` expressions was rejected, because it would introduce value equality with the problems described in R2.

### R4 – Collection interfaces

The code already uses the appropriate standard interfaces:

- Repository methods return `IReadOnlyList<TodoItem>`. The interface only exposes a read-only view: it does not make the list or its elements immutable, and a caller could cast it back to `List<T>` or change an entity. The repository state is protected by what is returned, not by the interface: every call returns a new list that contains cloned entities, so changes made by a caller never reach the stored items.
- `AddRangeAsync` accepts `IReadOnlyList<TodoItem>`, because it needs the count and enumerates the input more than once.
- Controllers and the MCP result type return `IReadOnlyList<TodoItemDto>`.
- `IEnumerable<T>` is used internally for the deferred query in `ApplyListQuery`.

No change is needed.

### R5 – Resource management

- The cross-process lock is a `FileStream` that is always acquired with `using`, so it is released even when an operation fails.
- `InfoController` disposes the `Process` object returned by `Process.GetCurrentProcess()`.
- The repositories keep no file handles or other unmanaged resources between operations, so implementing `IDisposable` or `IAsyncDisposable` would add a contract without a resource to release.

### R6 – Options classes instead of `IOptions<T>`

`JsonFileTodoOptions` and `InMemoryTodoOptions` are bound once at startup and registered as singletons. The standard options pattern (`IOptions<T>`) would add value with reloadable or validated configuration, which the application does not use. It would also require changing the repository constructors that tests use directly. The current approach is retained; configuration validation is reviewed in OVP-T3-32.

### R8 – `TodoConcurrencyException`

A dedicated exception type lets the API translate a version conflict into `409 Conflict` without inspecting messages. No framework exception expresses this domain conflict.

## 5. Deferred to OVP-T3-32

- **D1 – Duplicated sample data.** `Seed` and `AddSeedItem` are identical in both repositories. This is duplicated domain data rather than framework functionality.
- **D2 – Static file lock.** `FileLock` is static, so all JSON repository instances in a process share it, even when they use different files. This is safe but serializes unrelated storage files; whether it should be scoped per file path belongs to the concurrency review.
- **D3 – Blocking constructs in the JSON repository (mandatory fix).** The repository retries opening the lock file with `FileShare.None` for up to ten seconds and blocks the thread with `Thread.Sleep(50)` between attempts; file I/O is synchronous and the methods return completed tasks. Blocking constructs such as `Thread.Sleep` inside asynchronous code are not accepted in this project, so this is not a retained design decision but a required correction. T3-33 replaces this behavior with an awaitable process-local gate, asynchronous file I/O, first-access initialization and one explicitly approved bounded cancellable delay for recognized cross-process sharing conflicts. The Windows two-process and Linux three-container verification passed; see `t3-33-status.md` for current evidence and remaining verification.

## 6. Behavior and Contracts

- The list order and filters are unchanged. The comparer is equivalent to the former `OrderByDescending` / `ThenBy` chain, and both sorts are stable.
- `ITodoRepository`, the REST endpoints, the MCP tools and `docs/openapi.json` are unchanged.
- Thread safety, atomicity of batch inserts and the optimistic concurrency checks are unchanged: every operation still runs inside the same locks as before.
- No package dependencies were added.

## 7. Tests

| Test | Purpose |
|---|---|
| `TodoItemListOrderComparerTests` (5 tests) | Priority order, creation-time order within the same priority, equal items, `null` handling and sorting a mixed list |
| `JsonFileTodoRepositoryTests.GetAllAsync_ReturnsItemsByPriorityThenCreationTime` | Regression test of the list order in the JSON repository, read through a second instance from the persisted file |

The list order of the in-memory repository is covered by the existing `InMemoryTodoRepositoryTests.GetAllAsync_SortsByPriorityThenCreatedAt`, so no second ordering test was added for it. The existing filter, concurrency, batch and multi-instance tests cover the remaining changed code paths.

## 8. Verification

Because the synchronization primitives and the underlying collections changed, the verification includes the standalone multi-process integration test, which is not part of `dotnet test`.

| Check | Result |
|---|---|
| Release build | Passed, 0 warnings |
| Automated tests | 162 / 162 passed |
| Multi-process integration test (`scripts/test-multi-instance.ps1`, two API processes sharing one JSON file) | `ALL MULTI-PROCESS TESTS PASSED`: distinct instance IDs, shared-data visibility, stale-update rejection with `409`, 40 concurrent writes without data loss and a valid JSON file |

> The design and verification above describe T3-31 unless explicitly marked as a T3-33 follow-up. Its historical test counts are not current results.
